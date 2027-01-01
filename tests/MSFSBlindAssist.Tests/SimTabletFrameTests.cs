using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;
using El = MSFSBlindAssist.SimConnect.CoherentPmdgEfbClient.ScrapeElement;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The sim tablet's frames from another origin (STAB-14): an app such as GSX Remote or Navigraph Charts
/// lives in a cross-origin iframe, which the reader marks and the client reads in the frame's own
/// execution context. These pin how the client merges a frame's elements into the page and routes a
/// press on one of them back to its frame.
/// </summary>
public class SimTabletFrameTests
{
    private static El Page(int idx, string text, string kind = "static") => new() { idx = idx, kind = kind, text = text };
    private static El Marker(int idx, string origin, string size = "554x743") => new() { idx = idx, kind = "frame", text = size, value = origin };

    [Fact]
    public void AFrameMarker_IsReplacedByTheFramesElements_InPlace_WithItsIdxMovedToTheSlot()
    {
        var page = new List<El> { Page(1, "More apps", "tab"), Marker(2, "http://127.0.0.1:8744"), Page(3, "Notifications: 1") };
        var frames = new Dictionary<int, (int, List<El>)?>
        {
            [1] = (25, new List<El> { Page(1, "GSX Menu", "button"), Page(2, "Our iniBuilds A350 is Parked") }),
        };

        var merged = CoherentPmdgEfbClient.SpliceFrames(page, frames, out var slots);

        Assert.Equal(new[] { "More apps", "GSX Menu", "Our iniBuilds A350 is Parked", "Notifications: 1" }, merged.Select(e => e.text));
        Assert.Equal(new[] { 1, 1_000_001, 1_000_002, 3 }, merged.Select(e => e.idx));
        Assert.Equal(25, slots[1]);
        // The frame's own list is left alone: the client reuses it while the frame is unchanged.
        Assert.Equal(1, frames[1]!.Value.Item2[0].idx);
    }

    [Fact]
    public void APasswordBox_StaysSecretThroughAFrame_AndItsSetStillHandsOverTheListenerFunction()
    {
        var login = new El { idx = 5, controlType = "text", text = "Password, 7 characters", secret = true };
        var merged = CoherentPmdgEfbClient.SpliceFrames(new List<El> { Marker(2, "https://identity.api.navigraph.com") },
            new Dictionary<int, (int, List<El>)?> { [1] = (25, new List<El> { login }) }, out _);
        Assert.True(Assert.Single(merged).secret);

        // The reader's third argument is getEventListeners (STAB-13), never the shell's secret flag.
        using var client = CoherentPmdgEfbClient.ForSimTablet();
        string? secret = client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "x", "text", secret: true));
        string? plain = client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "x", "text", secret: false));
        Assert.Equal(plain, secret);
        Assert.Contains("getEventListeners", secret);
    }

    [Fact]
    public void AFrameInsideAFrame_IsSaid_UnlessItIsTooSmallToShowAnything()
    {
        var merged = CoherentPmdgEfbClient.SpliceFrames(new List<El> { Marker(1, "http://localhost:8083") },
            new Dictionary<int, (int, List<El>)?> { [1] = (10, new List<El> { Page(1, "Login"), Marker(2, "https://a.example", "300x200"), Marker(3, "https://b.example", "0x0") }) }, out _);

        Assert.Equal(new[] { "Login", CoherentPmdgEfbClient.NestedFrameLine }, merged.Select(e => e.text));
        Assert.False(merged[1].clickable);
    }

    [Fact]
    public void AFrameThatCannotBeReadYet_SaysSo_AndTakesNoSlot()
    {
        var page = new List<El> { Marker(4, "https://chartspanel-v8.navigraph.com") };
        var merged = CoherentPmdgEfbClient.SpliceFrames(page, new Dictionary<int, (int, List<El>)?> { [1] = null }, out var slots);

        Assert.Equal("This app's page is still loading.", Assert.Single(merged).text);
        Assert.Empty(slots);
    }

    [Fact]
    public void TwoFramesOfOneOrigin_AreTwoSlots_EachWithItsOwnContext()
    {
        var page = new List<El> { Marker(1, "http://127.0.0.1:8744"), Marker(2, "http://127.0.0.1:8744") };
        var frames = new Dictionary<int, (int, List<El>)?>
        {
            [1] = (10, new List<El> { Page(1, "First") }),
            [2] = (11, new List<El> { Page(1, "Second") }),
        };

        var merged = CoherentPmdgEfbClient.SpliceFrames(page, frames, out var slots);

        Assert.Equal(new[] { 1_000_001, 2_000_001 }, merged.Select(e => e.idx));
        Assert.Equal(10, slots[1]);
        Assert.Equal(11, slots[2]);
    }

    [Fact]
    public void APageWithNoFrame_IsReturnedAsItIs()
    {
        var page = new List<El> { Page(1, "Settings") };
        Assert.Same(page, CoherentPmdgEfbClient.SpliceFrames(page, new Dictionary<int, (int, List<El>)?>(), out var slots));
        Assert.Empty(slots);
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(990_001, null)]          // the SimBrief action stays the page's
    [InlineData(1_000_001, "1/1")]
    [InlineData(2_000_017, "2/17")]
    public void AnIdx_SaysWhichFrameItBelongsTo(int idx, string? expected)
    {
        var split = CoherentPmdgEfbClient.SplitFrameIdx(idx);
        Assert.Equal(expected, split == null ? null : $"{split.Value.Slot}/{split.Value.Local}");
    }

    [Theory]
    [InlineData("554x743", "554x743", true)]
    [InlineData("552x741", "554x743", true)]   // a border's few pixels
    [InlineData("0x0", "0x0", false)]          // every hidden app's frame
    [InlineData("610x738", "554x743", false)]
    [InlineData("", "554x743", false)]
    [InlineData("554x743", "", false)]
    public void AFramesWindow_MatchesItsMarker_BySize(string window, string marker, bool same) =>
        Assert.Equal(same, CoherentPmdgEfbClient.SameFrameSize(window, marker));

    [Fact]
    public void AFrameInstall_ThatAnswersWithoutTheMarker_IsAMiss_SoTheContextIsForgottenAfterThree()
    {
        const string marker = "MSFSBA_SIM_TABLET_INSTALLED";
        var ok = CoherentPmdgEfbClient.InstallOutcome((true, false, marker), marker);
        Assert.True(ok.Installed);

        var threw = CoherentPmdgEfbClient.InstallOutcome((true, false, "{\"exceptionDetails\":{}}"), marker);
        Assert.False(threw.Installed);
        Assert.Equal((false, false, ""), threw.Reply);   // booked like a timeout: a miss, never a read

        var failed = CoherentPmdgEfbClient.InstallOutcome((true, true, ""), marker);
        Assert.False(failed.Installed);
        Assert.True(failed.Reply.Failed);                  // an error reply stays one: forgotten at once
    }

    // The debugger names a frame only to a connection made after it (measured 2026-12-25): GSX and Navigraph Charts, opened for the
    // first time with the window already connected, read "still loading" for good.
    [Fact]
    public void AnUnreadFrame_RenewsTheConnection_AtGrowingPauses()
    {
        var renewal = new CoherentPmdgEfbClient.FrameRenewal();
        var at = new List<long>();
        for (long ms = 0; ms <= 200_000; ms += 100)
            if (renewal.Due(true, ms)) at.Add(ms);
        Assert.Equal(new long[] { 1_200, 3_600, 8_400, 18_000, 37_200, 75_600, 135_600, 195_600 }, at);
    }

    [Fact]
    public void AFrameReadAgain_StartsThePausesOver()
    {
        var renewal = new CoherentPmdgEfbClient.FrameRenewal();
        Assert.False(renewal.Due(true, 0));
        Assert.True(renewal.Due(true, 5_000));
        Assert.False(renewal.Due(false, 6_000));   // read
        Assert.False(renewal.Due(true, 60_000));   // another app's frame: its own first pause
        Assert.False(renewal.Due(true, 61_100));
        Assert.True(renewal.Due(true, 61_200));
    }

    [Fact]
    public void OnlyAFrameThePilotCanSee_IsWorthANewConnection()
    {
        static CoherentPmdgEfbClient.ScrapeElement Marker(string size) => new() { kind = "frame", text = size, value = "http://127.0.0.1:8744" };
        var read = new Dictionary<int, (int ContextId, List<CoherentPmdgEfbClient.ScrapeElement> Elements)?> { [1] = (7, new()), [2] = null };
        Assert.True(CoherentPmdgEfbClient.FrameUnread(new[] { Marker("468x636"), Marker("468x636") }, read));
        Assert.False(CoherentPmdgEfbClient.FrameUnread(new[] { Marker("468x636"), Marker("0x0") }, read));
        Assert.False(CoherentPmdgEfbClient.FrameUnread(new[] { Marker("468x636") }, read));
    }
}
