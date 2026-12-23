namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 03 Task 4: the seam between the display component and the MFD's line composition. The page and the screen model name no
/// type of the component's draw capture, nor the shape interpreter that reads one: composition reads the screen model alone.</summary>
public class A350MfdBoundaryTests
{
    private static readonly string[] EngineWords = { "A350DrawCapture", "DrawnText", "DrawnElement", "DrawnFrame", "DrawnShape", "Shapes" };

    [Theory]
    [InlineData("A350MfdPage.cs")]
    [InlineData("MfdScreen.cs")]
    public void Page_and_screen_name_no_engine_type(string file)
    {
        string path = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft", "A350", "Display", file);
        var found = File.ReadAllLines(path).Select((line, i) => (Line: i + 1, Text: line))
            .SelectMany(l => EngineWords.Where(w => l.Text.Contains(w, StringComparison.Ordinal)).Select(w => $"{file}:{l.Line}: {w}"))
            .ToList();
        Assert.Empty(found);
    }
}
