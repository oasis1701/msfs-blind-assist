using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The side-console circuit breakers, one switch per row of the generated
/// <see cref="C680BreakerTable"/> (tools/c680-gen/gen-breakers.js reads them out of the
/// package's SOV_Circuit_Breakers.xml). A pull is the model's own click code, built in
/// <see cref="C680Commands.For"/> from the same table: flip the breaker's L:var AND toggle the
/// electrical line it guards, only when the pick differs from the live state.
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildBreakerVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        foreach (var r in C680BreakerTable.Rows)
            AddSwitch(v, r.Key, r.LVar, r.Label, "In", "Pulled");
        return v;
    }
}
