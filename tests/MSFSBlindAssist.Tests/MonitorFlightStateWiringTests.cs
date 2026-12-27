namespace MSFSBlindAssist.Tests;

/// <summary>Both monitors take "is it paused" and "does a flight run" as delegates that default to the answer which
/// silences nothing, so a wiring line lost from MainForm fails no behaviour test. MainForm has no harness: the two
/// lines are pinned from the source ([TRF-23], [WX-16]).</summary>
public class MonitorFlightStateWiringTests
{
    [Theory]
    [InlineData("groundTrafficMonitor.PausedCheck = () => simConnectManager.IsPaused;")]
    [InlineData("FlightRuns = () => simConnectManager.FlightRunning")]
    public void MainForm_hands_the_monitors_the_simulators_own_state(string wiring)
        => Assert.Contains(wiring, File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "MainForm.cs")), StringComparison.Ordinal);
}
