using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ The continuous batch sorts by SimVar NAME, so two batched keys on ONE name shift every
/// later variable's struct slot and unrelated readouts start returning each other's values
/// (VAR-7).
///
/// ⚠️ VarNameCollisionTests exists for exactly this and does NOT cover the DA40: its aircraft
/// list (ComboLabelCollapseTests.AllAircraft) leaves this definition out.
///
/// ⚠️ Scoped to batch membership (Continuous AND IsAnnounced AND NOT ExcludeFromBatch), not to
/// every definition. Two keys may legitimately share a name when only one of them is batched, and
/// this aeroplane does that deliberately (a display var beside the sensor it is drawn from).
/// </summary>
public class CowsDA40VarNameCollisionTests
{
    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void NoTwoBatchedVariablesShareASimVarName(DA40Variant variant)
    {
        var vars = new CowsDA40Definition(variant).GetVariables();

        var collisions = vars
            .Where(kv => kv.Value.UpdateFrequency == UpdateFrequency.Continuous
                      && kv.Value.IsAnnounced
                      && !kv.Value.ExcludeFromBatch
                      && !string.IsNullOrWhiteSpace(kv.Value.Name))
            .GroupBy(kv => kv.Value.Name)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} <- {string.Join(", ", g.Select(x => x.Key))}")
            .ToList();

        Assert.True(collisions.Count == 0,
            $"{variant}: batched variables sharing one SimVar name, which drifts every later " +
            "struct slot: " + string.Join("; ", collisions));
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryVariableHasANameAndNoKeyIsItsOwnNameUnlessItIsAButton(DA40Variant variant)
    {
        // ⚠️ A button's Name is its own key, and that is load-bearing rather than sloppy: the
        // L:var it writes lives in the setter. So "this L:var is not bound as a Name" does NOT
        // mean the definition cannot already do it (DA40-17): search the whole source before
        // adding a button, or it duplicates one that exists.
        var vars = new CowsDA40Definition(variant).GetVariables();

        foreach (var kv in vars)
        {
            Assert.False(string.IsNullOrWhiteSpace(kv.Value.Name), $"{kv.Key} has no Name");
            // A key may name itself only when it binds no real variable: a BUTTON (the
            // L:var it writes lives in the setter) or a write-only proxy such as
            // DA40_G1000_BARO_SET, which exists purely to give MainForm a "_SET" key so the
            // subscale gets a text box. Anything else naming itself is a typo that would
            // register a nonexistent SimVar and read 0 forever.
            if (kv.Key == kv.Value.Name)
                Assert.True(kv.Value.RenderAsButton
                         || kv.Value.UpdateFrequency == UpdateFrequency.Never,
                    $"{kv.Key} names itself but is neither a button nor write-only");
        }
    }

}
