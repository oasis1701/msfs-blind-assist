using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>Who may stop the position stream taxi guidance and docking share, and that MainForm asks ([DCK-46]).</summary>
public class DockingPositionFeedTests
{
    [Theory]
    [InlineData(TaxiGuidanceState.Inactive, false, true)]
    [InlineData(TaxiGuidanceState.Arrived, false, true)]
    [InlineData(TaxiGuidanceState.ProgressiveHold, false, true)]
    [InlineData(TaxiGuidanceState.Inactive, true, false)]
    [InlineData(TaxiGuidanceState.Taxiing, false, false)]
    [InlineData(TaxiGuidanceState.LandingRollout, false, false)]
    public void The_position_stream_stops_only_when_neither_guidance_needs_it(TaxiGuidanceState taxi, bool docking, bool stops)
        => Assert.Equal(stops, DockingPositionFeed.MayStop(taxi, docking));

    // Taxi guidance keeps the stream running in Arrived for its own runway-clearing lines
    // (PositionStreamRequired): only a stream docking itself kept may be stopped on a frame.
    [Fact]
    public void Docking_releases_only_the_stream_it_kept()
    {
        var feed = new DockingPositionFeed();
        Assert.True(feed.OnTaxiEnded(TaxiGuidanceState.Arrived, dockingNeedsFeed: false));
        Assert.False(feed.OnFrame(TaxiGuidanceState.Arrived, dockingNeedsFeed: false));

        Assert.False(feed.OnTaxiEnded(TaxiGuidanceState.Inactive, dockingNeedsFeed: true));
        Assert.False(feed.OnFrame(TaxiGuidanceState.Inactive, dockingNeedsFeed: true));
        Assert.True(feed.OnFrame(TaxiGuidanceState.Inactive, dockingNeedsFeed: false));
        Assert.False(feed.OnFrame(TaxiGuidanceState.Inactive, dockingNeedsFeed: false));

        Assert.False(feed.OnTaxiEnded(TaxiGuidanceState.Inactive, dockingNeedsFeed: true));
        Assert.False(feed.OnFrame(TaxiGuidanceState.Taxiing, dockingNeedsFeed: false));
        Assert.False(feed.OnFrame(TaxiGuidanceState.Arrived, dockingNeedsFeed: false));
    }

    // MainForm cannot be built in a test, so its side is pinned from the source: the stream stops through
    // DockingPositionFeed at both places, after docking has seen the frame, and nowhere else but the Stop key.
    [Fact]
    public void MainForm_stops_the_stream_only_when_the_feed_says_so()
    {
        string source = Read("MainForm.Announcers.cs");
        const string needs = "dockingGuidanceManager?.NeedsPositionFeed == true";
        Assert.Contains($"if (_dockingFeed.OnTaxiEnded(newState, {needs}))\n                    StopSharedPositionStream();", source);
        Assert.Contains($"if (_dockingFeed.OnFrame(taxiGuidanceManager.State, {needs}))\n                StopSharedPositionStream();", source);
        Assert.Contains($"if (!DockingPositionFeed.MayStop(taxiGuidanceManager.State, {needs}))\n            simConnectManager.StartTaxiGuidanceMonitoring();", source);
        Assert.True(source.IndexOf("dockingGuidanceManager.UpdatePosition(", StringComparison.Ordinal)
                    < source.IndexOf("_dockingFeed.OnFrame(", StringComparison.Ordinal));
        // A stop that also takes docking's stand away ends both guidances: nothing is left to feed.
        const string stop = "simConnectManager.StopTaxiGuidanceMonitoring();";
        string judged = source.Replace("dockingGuidanceManager?.SetDestinationGate(null);\n        " + stop, "");
        Assert.Equal(2, judged.Split(stop).Length);
    }

    [Fact]
    public void Output_y_asks_docking_while_a_second_approach_is_awaited()
        => Assert.Contains("if (dockingGuidanceManager.IsActive || dockingGuidanceManager.NeedsPositionFeed)", Read("MainForm.Hotkeys.cs"));

    [Fact]
    public void A_lost_connection_and_a_loaded_flight_end_the_retry()
    {
        string source = Read("MainForm.AircraftSwitch.cs");
        Assert.Matches(@"private void OnConnectionLost\([^}]*\}[^}]*dockingGuidanceManager\?\.ForgetRetry\(\);", source);
        Assert.Matches(@"private void OnAircraftLoaded\([^}]*\}[^}]*dockingGuidanceManager\?\.ForgetRetry\(\);", source);
    }

    private static string Read(string file)
        => File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", file)).Replace("\r\n", "\n");
}
