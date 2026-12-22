using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Flow = FlowDefinition<C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;

/// <summary>
/// The Citation Sovereign+'s flows, one per phase of <see cref="C680FoProcedures"/>. A flow names the read-back read
/// after it (Run Related Flow finds it from there) and never latches it ([FOC-8]).
/// </summary>
public static class C680FoFlowDefinitions
{
    public static List<Flow> Build(Func<bool> manageYawDamper) =>
        C680FoProcedures.Build(manageYawDamper).Select(p =>
        {
            var flow = p.ToFlow();
            flow.RelatedChecklistGroupIds = C680FoReadbacks.All.Where(cl => cl.AfterFlows.Contains(p.Id)).Select(cl => cl.Id).ToArray();
            flow.LatchesReadbacks = false;
            return flow;
        }).ToList();
}

/// <summary>
/// The Citation Sovereign+'s checklist groups in flying order: each phase's action group, and each read-back
/// (<see cref="C680FoReadbacks"/>) right after the action group of the last flow it is read after.
/// </summary>
public static class C680FoChecklistDefinitions
{
    public static List<Group> Build(Func<bool> manageYawDamper)
    {
        var readbacks = C680FoReadbacks.BuildGroups();
        var groups = new List<Group>();
        foreach (var phase in C680FoProcedures.Build(manageYawDamper))
        {
            groups.Add(phase.ToGroup());
            foreach (var cl in C680FoReadbacks.All.Where(cl => cl.AfterFlows[^1] == phase.Id))
                groups.Add(readbacks.Single(g => g.Id == cl.Id));
        }
        return groups;
    }
}
