using MSFSBlindAssist.FirstOfficer;

namespace MSFSBlindAssist.FirstOfficer.Models;

/// <summary>
/// A named, ordered sequence of <see cref="FlowStep{TState}"/> items representing a phase-of-flight automation flow.
/// </summary>
public class FlowDefinition<TState>
    where TState : IFoStateEvaluator
{
    /// <summary>Unique ID, e.g. "ELECTRICAL_POWER_UP".</summary>
    public string Id { get; set; } = "";

    /// <summary>Display name shown in the flows list, e.g. "Electrical Power Up".</summary>
    public string Name { get; set; } = "";

    /// <summary>One-sentence description shown in the details panel.</summary>
    public string Description { get; set; } = "";

    /// <summary>Ordered list of steps.</summary>
    public List<FlowStep<TState>> Steps { get; set; } = new();

    /// <summary>
    /// Optional list of checklist group IDs whose items this flow will attempt to complete.
    /// Used by "Run Related Flow" from the Checklist tab.
    /// </summary>
    public IReadOnlyList<string> RelatedChecklistGroupIds { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Whether a finished run latches read-back (<c>*_CL</c>) groups too. True on every aircraft but the
    /// Citation Sovereign+, whose read-backs are challenge and response lists read AFTER the flow: each line
    /// mirrors the aircraft's live state or is answered by the pilot, so a flow never ticks or freezes them
    /// ([FOC-8]).
    /// </summary>
    public bool LatchesReadbacks { get; set; } = true;

    /// <summary>
    /// Every checklist group a finished run of this flow marks complete (FirstOfficerForm's
    /// flow-completion latch): <see cref="RelatedChecklistGroupIds"/>, plus the action group named
    /// after the flow (Id) and its read-back checklist (Id + "_CL") when
    /// <paramref name="groupExists"/> says the aircraft has them; no read-back at all when
    /// <see cref="LatchesReadbacks"/> is off. A step's checklist links must
    /// cover the lines it sets in ALL of these, or a failed write is latched complete.
    /// </summary>
    public IEnumerable<string> CompletionGroupIds(Func<string, bool> groupExists)
    {
        var ids = new List<string>();
        foreach (var id in RelatedChecklistGroupIds)
            if (!ids.Contains(id) && (LatchesReadbacks || !IsReadback(id))) ids.Add(id);
        foreach (var id in new[] { Id, Id + "_CL" })
            if (!ids.Contains(id) && groupExists(id) && (LatchesReadbacks || !IsReadback(id))) ids.Add(id);
        return ids;
    }

    private static bool IsReadback(string groupId) => groupId.EndsWith("_CL", StringComparison.Ordinal);
}
