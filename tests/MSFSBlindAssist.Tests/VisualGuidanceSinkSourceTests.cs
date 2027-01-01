using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Visual guidance steers its flare on the sink rate (VG-27), so it must be given the aircraft's true one.
/// The registration needs a live SimConnect, so the source is read instead.
/// </summary>
public class VisualGuidanceSinkSourceTests
{
    [Fact]
    public void Visual_guidance_is_given_the_true_vertical_velocity_not_the_indicated_one()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(),
            "MSFSBlindAssist", "SimConnect", "SimConnectManager.Setup.cs"));

        // The struct's seventh field, VerticalSpeedFPM, is the definition's seventh variable.
        var names = Regex.Matches(source, @"AddToDataDefinition\(DATA_DEFINITIONS\.VISUAL_GUIDANCE_DATA, ""([^""]+)"", ""([^""]+)""")
            .Select(m => (Variable: m.Groups[1].Value, Unit: m.Groups[2].Value)).ToList();

        Assert.True(names.Count > 6, "the visual guidance data definition was not found");
        Assert.True(names[6] == ("VELOCITY WORLD Y", "feet per minute"),
            $"Visual guidance's vertical speed is read from {names[6]}. VERTICAL SPEED is the indicated figure, seconds "
            + "behind the aircraft on some: on the COWS DA40 it still read 360 ft/min down when the aircraft was at 170, "
            + "and the flare asked for over a degree of nose-up too much. See VG-27 in docs/invariants/visual-guidance.md.");
        Assert.DoesNotContain(names, n => n.Variable == "VERTICAL SPEED");
    }
}
