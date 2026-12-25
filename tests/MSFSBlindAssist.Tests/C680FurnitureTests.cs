using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Cockpit Furniture panel: each item shows its state, and a side window is held by its handles and by the air as the
/// model's own click code holds it, with BA saying which. The write strings are pinned in the command listing.
/// </summary>
public class C680FurnitureTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();
    private static string? LVarOf(string key) => Vars.TryGetValue(key, out var d) ? d.Name : null;

    [Fact]
    public void EveryRowShowsItsState()
    {
        foreach (var key in new SkywardC680Definition().GetPanelControls()["Cockpit Furniture"])
            Assert.True(Vars[key].RenderAsSlider || Vars[key] is { IsAnnounced: true, ValueDescriptions.Count: 2 }, key);
    }

    /// <summary>The curtain loads at 0, bunched at the end of its rail: open.</summary>
    [Fact]
    public void TheCurtainIsOpenAtZero()
        => Assert.Equal(("Open", "Closed"), (Vars["C680_CURTAIN"].ValueDescriptions[0], Vars["C680_CURTAIN"].ValueDescriptions[1]));

    /// <summary>A window's write checks the ground and its own side's two handles, and never turns a handle.</summary>
    [Theory]
    [InlineData("C680_WINDOW_L", "L")]
    [InlineData("C680_WINDOW_R", "R")]
    public void AWindowWriteChecksItsOwnHandlesAndMovesNothingElse(string key, string side)
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
        {
            string code = Assert.Single(C680Commands.For(key, 1, sim, LVarOf)).Code;
            Assert.StartsWith("(A:SIM ON GROUND, Bool) ", code);
            Assert.Contains($"(L:Window_Frame_Handle_1_{side}, Bool) and", code);
            Assert.Contains($"(L:Window_Frame_Handle_2_{side}, Bool) and", code);
            Assert.EndsWith($"if{{ 1 (>L:Window_Frame_{side}) }}", code);
            Assert.Equal(code.IndexOf("(>", StringComparison.Ordinal), code.LastIndexOf("(>", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(1.0, 1.0, 1.0, 0.0, null)]
    [InlineData(1.0, 0.0, 1.0, 0.0, "Left Side Window Upper Handle locked, Left Side Window stays Closed")]
    [InlineData(1.0, 1.0, 0.0, 1.0, "Left Side Window Lower Handle locked, Left Side Window stays Open")]
    [InlineData(1.0, 0.0, 0.0, 0.0, "Left Side Window Upper Handle locked, Left Side Window Lower Handle locked, Left Side Window stays Closed")]
    [InlineData(0.0, 1.0, 1.0, 0.0, "In the air, Left Side Window stays Closed")]
    [InlineData(null, null, null, 0.0, null)]
    public void AWindowThatStaysSaysWhy(double? onGround, double? upper, double? lower, double now, string? expected)
        => Assert.Equal(expected, SkywardC680Definition.WindowRefusal(Vars["C680_WINDOW_L"], now, onGround,
            C680Commands.WindowHandles["C680_WINDOW_L"].Select(h => Vars[h]).Zip(new[] { upper, lower }).ToArray()));
}
