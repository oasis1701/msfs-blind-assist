using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Step = FlowStep<C680FoStateEvaluator>;
using Item = ChecklistItem<C680FoActionExecutor, C680FoStateEvaluator>;
using Flow = FlowDefinition<C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;

/// <summary>
/// One Citation Sovereign+ phase, built ONCE into both of its halves: the flow the First Officer runs and the
/// action checklist that mirrors it (the DA40 profile's shape). Every write step is its own action line, whose
/// tick fires the same write and whose auto-detect condition is the step's own "Already set" condition; every
/// Captain step is a Captain line, in its place in the order; a wait or a read-only check is flow-only and has no
/// line. A test (<see cref="C680FoTests"/>) is a plain action line, judged by what it says ([FOC-9]). Built
/// together, the two cannot drift apart (FO-7).
///
/// A step links only its own action line: the read-backs read after the flows mirror the aircraft's state and are
/// never ticked by a step ([FOC-8], <see cref="C680FoReadbacks"/>).
///
/// A line whose state comes slowly (the APU running, an engine running, a generator on line) holds its tick open
/// until it reads done (FO-11), for as long as the flow's own wait on that state allows (<see cref="TickHolds"/>):
/// the 10-second grace after a tick would otherwise say "Unable to complete" over a start going normally.
/// </summary>
internal sealed class C680FoPhase
{
    /// <summary>How often a held tick reads its line's state: the flow's own wait reads each second too.</summary>
    public const int TickHoldPollMs = 1000;

    public C680FoPhase(string id, string name, string description)
    {
        Id = id;
        Name = name;
        Description = description;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }

    public List<Step> Steps { get; } = new();
    public List<Item> Items { get; } = new();

    private readonly Dictionary<string, int> _tickHolds = new(StringComparer.Ordinal);

    /// <summary>Action line id → how many seconds its tick holds open for its state: the timeout of the flow's
    /// read-only wait on the same state, later in the phase. A line no such wait follows holds nothing.</summary>
    public IReadOnlyDictionary<string, int> TickHolds => _tickHolds;

    public Flow ToFlow() => new() { Id = Id, Name = Name, Description = Description, Steps = Steps };

    public Group ToGroup() => new() { Id = Id, Name = Name, Items = Items };

    // -----------------------------------------------------------------------
    // Builders
    // -----------------------------------------------------------------------

    /// <summary>A switch the First Officer sets: "Already set" and the action line both read
    /// <paramref name="field"/> through <paramref name="isSet"/>.</summary>
    public C680FoPhase Set(string id, string label, string key, int value, string field, Func<double, bool> isSet)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitch,
            EventName = key, TargetValue = value,
            SkipCondition = s => isSet(s.GetValue(field)),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id));
        Items.Add(Auto(id, label, field, isSet, e => e.Set(key, value)));
        return this;
    }

    /// <summary>A switch set to the value its own key reads: the common case.</summary>
    public C680FoPhase Set(string id, string label, string key, int value)
        => Set(id, label, key, value, key, v => Math.Abs(v - value) < 0.5);

    /// <summary>Several switches set by one step (both landing lights), detected on one field.</summary>
    public C680FoPhase Multi(string id, string label, (string Key, int Value)[] writes, string field,
        Func<double, bool> isSet)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitchMultiple,
            MultiActions = writes.Select(w => (w.Key, (int?)w.Value)).ToList(),
            SkipCondition = s => isSet(s.GetValue(field)),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id));
        Items.Add(Auto(id, label, field, isSet, async e =>
        {
            bool ok = true;
            foreach (var (key, value) in writes) ok &= await e.Set(key, value);
            return ok;
        }));
        return this;
    }

    /// <summary>
    /// A press, or a control whose "Already set" reads another field (a starter, done once the engine runs), or a
    /// press with no "Already set". With <paramref name="field"/> its line is detected there; without one the
    /// line is a plain action the pilot ticks to run it. A test's line is always a plain action: it is judged by
    /// the result it says, never by a switch position its test moves through ([FOC-9]); its field only lets the
    /// flow say "Already set".
    /// </summary>
    public C680FoPhase Run(string id, string label, string key, int value, string? field = null,
        Func<double, bool>? isSet = null)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitch,
            EventName = key, TargetValue = value,
            SkipCondition = field != null && isSet != null ? s => isSet(s.GetValue(field)) : null,
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id));
        Items.Add(field != null && isSet != null && !C680FoTests.Handles(key)
            ? Auto(id, label, field, isSet, e => e.Set(key, value))
            : Action(id, label, (e, _) => e.Set(key, value)));
        return this;
    }

    /// <summary>Writes sent one after the other with no "Already set" (the seat belt sign recycled off, then
    /// on): the movement is the point. Its line is a plain action the pilot ticks to run it.</summary>
    public C680FoPhase Sequence(string id, string label, (string Key, int Value)[] writes)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitchMultiple,
            MultiActions = writes.Select(w => (w.Key, (int?)w.Value)).ToList(),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id));
        Items.Add(Action(id, label, async (e, _) =>
        {
            foreach (var (key, value) in writes) await e.Set(key, value);
        }));
        return this;
    }

    /// <summary>A read-only check: waits for <paramref name="field"/>, never writes, skipped on a timeout. Flow-only:
    /// it has no line and ticks none. An earlier action line detected on the same field holds its tick open this
    /// long (FO-11).</summary>
    public C680FoPhase Check(string id, string label, string field, Func<double, bool> holds, int timeoutSeconds)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.WaitForCondition,
            ConditionFieldName = field,
            Condition = holds,
            TimeoutSeconds = timeoutSeconds,
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, null));
        foreach (var item in Items)
            if (item.Type == ChecklistItemType.AutoDetectable && item.StateFieldName == field)
                _tickHolds[item.Id] = Math.Max(timeoutSeconds, _tickHolds.GetValueOrDefault(item.Id));
        return this;
    }

    /// <summary>A fixed wait (the batteries' 30 seconds after STOP). Flow-only.</summary>
    public C680FoPhase Wait(string id, string label, int seconds)
    {
        Steps.Add(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.WaitSeconds,
            WaitSeconds = seconds,
        });
        return this;
    }

    /// <summary>A Captain item: spoken in its place in the order, never written; "Already set" when
    /// <paramref name="done"/> reads true (the throttles already at idle).</summary>
    public C680FoPhase Captain(string id, string text, Func<C680FoStateEvaluator, bool>? done = null)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = text,
            ActionType = FlowStepActionType.CaptainReminder,
            ReminderText = text,
            SkipCondition = done,
        }, id));
        Items.Add(new Item
        {
            Id = id, GroupId = Id, Label = text,
            Type = ChecklistItemType.CaptainReminder,
            ManualCompletionAllowed = true,
            ReminderText = text,
        });
        return this;
    }

    // -----------------------------------------------------------------------
    // Modifiers, applied to the step and line just added
    // -----------------------------------------------------------------------

    /// <summary>The last step (and its line) must not be performed in this state: nothing is sent,
    /// <paramref name="text"/> is spoken, its lines stay open (FlowStep.LeaveAloneWhen).</summary>
    public C680FoPhase LeaveAlone(Func<C680FoStateEvaluator, bool> when, string text)
    {
        var step = Steps[^1];
        step.LeaveAloneWhen = when;
        step.LeaveAloneText = text;
        if (Items.Count > 0 && Items[^1].Id == step.Id)
        {
            Items[^1].LeaveAloneWhen = when;
            Items[^1].LeaveAloneText = text;
        }
        return this;
    }

    /// <summary>The last step (a wait on what an earlier write sets going) runs only when <paramref name="stepId"/>
    /// was sent this run; otherwise it passes silently (FlowStep.RunOnlyIfStepSent).</summary>
    public C680FoPhase RunOnlyIfSent(string stepId)
    {
        Steps[^1].RunOnlyIfStepSent = stepId;
        return this;
    }

    /// <summary>A failure of the last step stops the flow (an engine did not start, a guard does not hold).</summary>
    public C680FoPhase StopOnFailure()
    {
        Steps[^1].FailurePolicy = FlowStepFailurePolicy.Stop;
        return this;
    }

    // -----------------------------------------------------------------------

    private static Step Link(Step step, string? actionLine)
    {
        step.CompletesChecklistItemId = actionLine;
        return step;
    }

    // A line detected on its own state. Its tick presses, then, when a later wait in the flow watches the same
    // state, holds open until that state reads done or the wait's time is up (FO-11). The press has released the
    // executor's gate by then, so the hold never blocks WaitForDispatchDrainAsync.
    private Item Auto(string id, string label, string field, Func<double, bool> isSet,
        Func<C680FoActionExecutor, Task<bool>> press) => new()
    {
        Id = id, GroupId = Id, Label = label,
        Type = ChecklistItemType.AutoDetectable,
        AutoCompleteAllowed = true,
        ManualCompletionAllowed = true,
        StateFieldName = field,
        StateCondition = isSet,
        RevertBehavior = RevertBehavior.RevertToState,
        CheckAction = async (e, s) =>
        {
            if (!await press(e)) return;
            if (_tickHolds.TryGetValue(id, out int seconds))
                await HoldUntilAsync(() => s.GetValue(field), isSet, seconds, ms => Task.Delay(ms));
        },
    };

    /// <summary>
    /// Reads <paramref name="read"/> every <see cref="TickHoldPollMs"/> until <paramref name="isSet"/> holds or
    /// <paramref name="seconds"/> have passed; an unread (NaN) state keeps waiting. True when it held. Pure but for
    /// <paramref name="delay"/>.
    /// </summary>
    internal static async Task<bool> HoldUntilAsync(Func<double> read, Func<double, bool> isSet, int seconds, Func<int, Task> delay)
    {
        for (int waited = 0; waited < seconds * 1000; waited += TickHoldPollMs)
        {
            double v = read();
            if (!double.IsNaN(v) && isSet(v)) return true;
            await delay(TickHoldPollMs);
        }
        double last = read();
        return !double.IsNaN(last) && isSet(last);
    }

    private Item Action(string id, string label, Func<C680FoActionExecutor, C680FoStateEvaluator, Task> action) => new()
    {
        Id = id, GroupId = Id, Label = label,
        Type = ChecklistItemType.Actionable,
        ManualCompletionAllowed = true,
        CheckAction = action,
    };
}
