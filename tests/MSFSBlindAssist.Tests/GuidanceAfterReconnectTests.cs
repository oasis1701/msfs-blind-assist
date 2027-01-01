using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>A guidance mode left on through a lost connection is silent until its frames come again, and they do ([SIM-27]).</summary>
[Collection("TaxiFrameClock")]
public sealed class GuidanceAfterReconnectTests : IDisposable
{
    public GuidanceAfterReconnectTests() => TaxiSteeringTone.Headless = true;
    public void Dispose() => TaxiSteeringTone.Headless = false;

    [Fact]
    public void A_stream_wanted_before_the_connection_was_lost_is_missing_on_the_next()
    {
        var streams = new GuidanceStreams();
        streams.ConnectionOpened();
        streams.Want(GuidanceStream.Taxi);
        streams.Asked(GuidanceStream.Taxi);
        Assert.Empty(streams.Missing());

        streams.ConnectionOpened();
        Assert.Equal(new[] { GuidanceStream.Taxi }, streams.Missing());
        streams.Asked(GuidanceStream.Taxi);
        Assert.Empty(streams.Missing());
    }

    [Fact]
    public void A_mode_switched_on_or_off_without_a_connection_counts()
    {
        var streams = new GuidanceStreams();
        streams.Want(GuidanceStream.Visual);
        streams.Want(GuidanceStream.HandFly);
        streams.Drop(GuidanceStream.HandFly);
        streams.ConnectionOpened();
        Assert.Equal(new[] { GuidanceStream.Visual }, streams.Missing());
    }

    [Fact]
    public void A_silenced_steering_tone_sounds_again_with_the_next_frame()
    {
        using var tone = new TaxiSteeringTone();
        tone.Start();
        tone.UpdateHeadingError(-40);
        Assert.True(tone.IsTonePlaying);
        tone.Silence();
        Assert.False(tone.IsTonePlaying);
        tone.UpdateHeadingError(-40);
        Assert.True(tone.IsTonePlaying);
    }

    [Fact]
    public void Hand_fly_is_silent_from_the_loss_to_the_next_frame()
    {
        using var handFly = new HandFlyManager(new SpeechCapture());
        handFly.UpdateSettings(HandFlyFeedbackMode.TonesOnly, HandFlyWaveType.Sine, 0.0001, false, false);
        handFly.Toggle();
        Assert.Equal(0.0001, handFly.ToneVolumeForTests);
        handFly.OnConnectionLost();
        Assert.Equal(0, handFly.ToneVolumeForTests);
        // The settings saved meanwhile do not bring the last frame's note back.
        handFly.UpdateSettings(HandFlyFeedbackMode.TonesOnly, HandFlyWaveType.Sine, 0.0002, false, false);
        Assert.Equal(0, handFly.ToneVolumeForTests);
        handFly.ProcessPitchUpdate(2);
        Assert.Equal(0.0002, handFly.ToneVolumeForTests);
        handFly.Reset();
    }

    // The managers' tones open a device and MainForm and SimConnectManager cannot be built in a test: pinned from the source.
    [Fact]
    public void Every_guidance_with_a_tone_is_silenced_as_the_connection_goes()
    {
        string lost = Body(Read("MainForm.AircraftSwitch.cs"), "private void OnConnectionLost(");
        foreach (string manager in new[] { "taxiGuidanceManager", "dockingGuidanceManager", "visualGuidanceManager", "takeoffAssistManager", "handFlyManager" })
            Assert.Contains($"{manager}?.OnConnectionLost();", lost);
    }

    [Fact]
    public void The_streams_are_asked_for_again_once_a_flight_runs()
    {
        // The flight left with the last connection ends the modes first.
        AssertBefore(Body(Read("MainForm.Announcers.cs"), "private void ProcessEventBatch("),
            "simConnectManager.CheckFlightLeft();", "simConnectManager.ResumeGuidanceStreams();");
        AssertBefore(Body(Read("SimConnect/SimConnectManager.Monitoring.cs"), "public void ResumeGuidanceStreams("),
            "!FlightRunning) return;", "_guidanceStreams.Missing()");
    }

    [Theory]
    [InlineData("TakeoffAssist", "TakeoffAssist")]
    [InlineData("TaxiGuidance", "Taxi")]
    [InlineData("HandFly", "HandFly")]
    [InlineData("VisualGuidance", "Visual")]
    public void Starting_and_stopping_a_stream_count_without_a_connection_too(string method, string stream)
    {
        string source = Read("SimConnect/SimConnectManager.Monitoring.cs");
        string start = Body(source, $"public void Start{method}Monitoring("), stop = Body(source, $"public void Stop{method}Monitoring(");
        const string guard = "if (!IsConnected || simConnect == null) return;";
        AssertBefore(start, $"_guidanceStreams.Want(GuidanceStream.{stream});", guard);
        AssertBefore(start, guard, $"_guidanceStreams.Asked(GuidanceStream.{stream});");
        AssertBefore(stop, $"_guidanceStreams.Drop(GuidanceStream.{stream});", guard);
        Assert.Contains($"case GuidanceStream.{stream}: Start{method}Monitoring(", Body(source, "public void ResumeGuidanceStreams("));
    }

    [Fact]
    public void Each_new_connection_starts_with_nothing_asked_for()
        => Assert.Matches(@"simConnect = new Microsoft[^\n]*\n\s*_guidanceStreams\.ConnectionOpened\(\);", Read("SimConnect/SimConnectManager.cs"));

    private static void AssertBefore(string text, string first, string second)
    {
        int a = text.IndexOf(first, StringComparison.Ordinal), b = text.IndexOf(second, StringComparison.Ordinal);
        Assert.True(a >= 0 && b > a, $"'{first}' must stand before '{second}'");
    }

    /// <summary>A member's text, to the first line that closes it at its own indentation.</summary>
    private static string Body(string source, string signature)
    {
        int at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return Regex.Match(source[at..], @"^.*?\n    \}", RegexOptions.Singleline).Value;
    }

    private static string Read(string file)
        => File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", file)).Replace("\r\n", "\n");
}
