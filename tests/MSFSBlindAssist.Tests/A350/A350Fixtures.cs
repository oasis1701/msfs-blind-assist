using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The A350 display captures the tests read (A350/Fixtures), each loaded fresh, so a test that changes one never
/// changes another's.</summary>
internal static class A350Fixtures
{
    public static string Dir => Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "tests", "MSFSBlindAssist.Tests", "A350", "Fixtures");

    /// <summary>The capture saved as <paramref name="file"/> (its name with ".json"), its shapes in their place as the display service
    /// gives it.</summary>
    public static A350DrawCapture Capture(string file) => A350ShapesPlace.Corrected(
        JsonSerializer.Deserialize<A350DrawCapture>(File.ReadAllText(Path.Combine(Dir, file)), A350DrawCapture.Json)!);

    /// <summary>The own capture of the display of class <paramref name="displayClass"/> in a whole-unit capture (the records whose
    /// <c>Display</c> is its entry, in its own coordinates), as the display service holds it in a screen's reading; null when the
    /// unit started no such display (off, starting, failed).</summary>
    public static A350DrawCapture? OwnOf(string file, string displayClass) =>
        A350UnitSplit.Split(Capture(file)).Where(s => s.Display.Class == displayClass).Select(s => s.Own).FirstOrDefault();
}
