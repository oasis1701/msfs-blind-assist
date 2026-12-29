using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ The SimConnect data-definition budget is 1000 per connection, and overflowing it does not
/// throw — it strands whatever registered last. `SetupDataDefinitions` registers the bulk vars
/// last so that an overflow strands some of those and not aircraft detection, but that is a
/// cushion, not a fix, so the count is asserted here.
/// </summary>
public class CowsDA40DefinitionBudgetTests
{
    // Deliberately far below 1000: this is a tripwire, not the limit, so a change that doubles the
    // definition count has to justify itself here.
    private const int Tripwire = 600;

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void TheDefinitionCountStaysWellInsideTheBudget(DA40Variant variant)
    {
        var vars = new CowsDA40Definition(variant).GetVariables();

        // A Continuous+IsAnnounced var rides the shared batch and takes no individual def;
        // everything else registers one. Events register no data definition at all.
        int batched = vars.Count(kv => kv.Value.UpdateFrequency == UpdateFrequency.Continuous
                                    && kv.Value.IsAnnounced
                                    && !kv.Value.ExcludeFromBatch);
        int individual = vars.Count(kv => kv.Value.Type != SimVarType.Event) - batched;

        Assert.True(individual < Tripwire,
            $"{variant}: {individual} individual data definitions ({vars.Count} variables, " +
            $"{batched} batch-covered). The ceiling is 1000 per connection and overflow " +
            "strands aircraft detection rather than throwing.");
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryBatchedVariableFitsTheBatchesTheManagerBuilds(DA40Variant variant)
    {
        // ⚠️ A batch holds 300. The count matters because the batch SORTS BY NAME and a
        // variable's struct slot is its position, so the split point is not cosmetic.
        var vars = new CowsDA40Definition(variant).GetVariables();
        int batched = vars.Count(kv => kv.Value.UpdateFrequency == UpdateFrequency.Continuous
                                    && kv.Value.IsAnnounced
                                    && !kv.Value.ExcludeFromBatch);

        Assert.True(batched < 900,
            $"{variant}: {batched} batch-covered variables would need more than three batches.");
    }
}
