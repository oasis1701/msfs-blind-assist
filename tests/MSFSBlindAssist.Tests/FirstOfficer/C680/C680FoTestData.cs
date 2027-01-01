using System.Collections.Generic;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>The Citation Sovereign+ First Officer as the window builds it: its phases, flows and checklist groups.</summary>
internal static class C680FoTestData
{
    public static List<C680FoPhase> Phases(bool manageYawDamper = true) => C680FoProcedures.Build(() => manageYawDamper);

    public static List<FlowDefinition<C680FoStateEvaluator>> Flows(bool manageYawDamper = true) => C680FoFlowDefinitions.Build(() => manageYawDamper);

    public static List<ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>> Groups()
        => C680FoChecklistDefinitions.Build(() => true);
}
