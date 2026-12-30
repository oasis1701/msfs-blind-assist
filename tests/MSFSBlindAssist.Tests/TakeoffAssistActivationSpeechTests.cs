using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// How Takeoff Assist says it is on. Pressed by hand, the sentence interrupts. Started by the line-up (the default setting), it follows
/// "Lined up, Runway 34L. Hold position.", whose stop cue two interrupting sentences cut off (OTHH 34L, 2026-12-26: three sentences
/// within a tenth of a second, only the last one heard).
/// </summary>
public class TakeoffAssistActivationSpeechTests
{
    private const string Active = "Takeoff assist active legacy mode, runway 34L at OTHH";

    /// <summary>Legacy mode: no tone generator, so the manager runs headless.</summary>
    private static SpeechCapture Activate(bool? queued, double heading = 336)
    {
        var speech = new SpeechCapture();
        using var manager = new TakeoffAssistManager(speech, useLegacyMode: true, useEnableCallouts: true);
        manager.SetRunwayReference(25.2554, 51.6054, 338.17, 336, "34L", "OTHH");
        if (queued is bool q) manager.Toggle(25.2556, 51.6053, heading, 2, queued: q);
        else manager.Toggle(25.2556, 51.6053, heading, 2);
        return speech;
    }

    [Fact]
    public void The_line_ups_activation_waits_for_hold_position()
    {
        var speech = Activate(queued: true);
        Assert.Equal(new[] { Active }, speech.All);
        Assert.Empty(speech.Interrupts);
    }

    [Fact]
    public void A_pressed_activation_interrupts_as_before()
        => Assert.Equal(new[] { Active }, Activate(queued: null).Interrupts);

    private const string Warning = "Warning: heading 341, runway heading 336. Turn left to align before rolling.";

    [Fact]
    public void A_wrong_heading_at_line_up_is_said_after_hold_position_too()
    {
        var speech = Activate(queued: true, heading: 341);
        Assert.Equal(new[] { Active, Warning }, speech.All);
        Assert.Empty(speech.Interrupts);
    }

    [Fact]
    public void A_wrong_heading_after_a_press_interrupts_as_before()
        => Assert.Equal(new[] { Active, Warning }, Activate(queued: null, heading: 341).Interrupts);

    // The wiring, from the source text: MainForm cannot be built in a test.
    [Fact]
    public void The_line_up_posts_its_activation_and_queues_its_sentence()
    {
        string hotkeys = Source("MainForm.Hotkeys.cs");
        Assert.Matches(new Regex(@"OnTaxiGuidanceRequestTakeoffAssistAutoActivate\([^)]*\)\s*\{(\s*//[^\n]*)*\s*SafeBeginInvoke\(ActivateTakeoffAssistOnLineup\);"),
            hotkeys);
        Assert.Contains("announcer.Announce(\"Activating takeoff assist.\");", hotkeys);
        Assert.Contains("queued: _takeoffAssistFromLineup", Source("MainForm.Announcers.cs"));
    }

    private static string Source(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
                return File.ReadAllText(Path.Combine(dir.FullName, "MSFSBlindAssist", file));
        throw new InvalidOperationException($"MSFSBlindAssist.sln was not found above {AppContext.BaseDirectory}");
    }
}
