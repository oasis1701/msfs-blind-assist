using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Pins when a change to GSX's own "message" slot (the follow-me / marshaller /
/// idle banner text — the pre-Remote-API transport's primary announcement stream)
/// is worth speaking. Mirrors the old PublishLiveServiceText policy: exact repeats
/// and digit-only ticks are silent; an empty/invisible slot says nothing.
/// </summary>
public class GsxMessageAnnounceGateTests
{
    [Fact]
    public void First_non_empty_text_announces()
        => Assert.True(GsxMessageAnnounceGate.ShouldAnnounce("", "Follow me car is approaching."));

    [Fact]
    public void Same_text_again_is_silent()
        => Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Follow me car is approaching.", "Follow me car is approaching."));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_slot_is_silent(string current)
        => Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Anything before", current));

    [Fact]
    public void A_digit_only_change_is_a_counter_tick_not_news()
        => Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Pushback in 5 seconds", "Pushback in 4 seconds"));

    [Fact]
    public void A_digit_run_that_changes_length_is_still_a_tick()
        => Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Waiting, 10 seconds", "Waiting, 9 seconds"));

    [Fact]
    public void A_wording_change_announces()
        => Assert.True(GsxMessageAnnounceGate.ShouldAnnounce("Follow me car is approaching.", "Follow me car has arrived. Follow it to your parking."));

    [Fact]
    public void A_digit_run_glued_to_a_letter_is_an_identifier_and_announces()
    {
        // "…to gate B25" -> "…to gate B27" is a reassignment, not a counter tick.
        Assert.True(GsxMessageAnnounceGate.ShouldAnnounce("Follow me to gate B25", "Follow me to gate B27"));
        Assert.True(GsxMessageAnnounceGate.ShouldAnnounce("Stand A6 assigned", "Stand A7 assigned"));
    }

    [Fact]
    public void The_gate_itself_treats_a_blank_as_silent_and_an_exact_repeat_as_silent()
    {
        // The CALLER (GsxService.AnnounceMessageIfChanged) resets its last-spoken text when
        // the slot blanks — the pre-Remote-API ClearLastTooltip policy — so the same banner
        // shown again after a gap IS spoken again. That reset is the caller's; the pure gate
        // only ever answers "is this text, against that last-spoken text, worth speaking".
        Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Set parking brake.", ""));
        Assert.False(GsxMessageAnnounceGate.ShouldAnnounce("Set parking brake.", "Set parking brake."));
        Assert.True(GsxMessageAnnounceGate.ShouldAnnounce("", "Set parking brake."));
    }

    // OMDB, 2026-12-24: the slot showed the figure, went blank and showed it again, every 15 s for minutes.
    [Theory]
    [InlineData("Baggage loading progress 37%", "Baggage loading progress 37%", true)]
    [InlineData("Baggage loading progress 37%", "Baggage loading progress 55%", true)]
    [InlineData("10/286 passengers boarded", "20/286 passengers boarded", true)]
    [InlineData("10/286 passengers boarded", "Baggage loading progress 37%", false)]   // the first of its kind
    [InlineData("Passengers boarding starting", "10/286 passengers boarded", false)]
    [InlineData("Release parking brake", "Release parking brake", false)]              // a reminder
    [InlineData("Waiting for your action: open R Entry 5", "Waiting for your action: open R Entry 5", false)]
    public void A_progress_figure_shown_again_is_a_tick_and_an_instruction_is_not(string said, string text, bool tick) =>
        Assert.Equal(tick, GsxMessageAnnounceGate.IsProgressTick(said, text));

    // GSX showed one error five times as a flight loaded, 0.2 to 3.7 s apart, a blank between each (2026-12-24).
    [Theory]
    [InlineData("SimBrief Error", 0.3, true)]
    [InlineData("SimBrief Error", 4.9, true)]
    [InlineData("SimBrief Error", 5.0, false)]    // a reminder
    [InlineData("Release parking brake", 0.3, false)]
    public void A_banner_back_at_once_is_a_flicker_and_later_a_reminder(string text, double seconds, bool flicker)
    {
        var said = new DateTime(2026, 12, 24, 6, 4, 0, DateTimeKind.Utc);
        Assert.Equal(flicker, GsxMessageAnnounceGate.IsFlicker("SimBrief Error", said, text, said.AddSeconds(seconds)));
    }

    // GSX restarted ("Restart GSX", or the connection gone) and shows its first progress figure: that session has said nothing yet.
    [Fact]
    public void A_new_gsx_session_is_not_held_to_what_the_last_one_said()
    {
        var at = new DateTime(2026, 12, 24, 6, 4, 0, DateTimeKind.Utc);
        var said = new GsxSaidBanner();
        Assert.False(said.Repeats("Baggage loading progress 37%", at));
        said.Said("Baggage loading progress 37%", at);
        Assert.True(said.Repeats("Baggage loading progress 37%", at.AddSeconds(1)));
        Assert.True(said.Repeats("Baggage loading progress 55%", at.AddMinutes(10)));

        said.Clear();
        Assert.False(said.Repeats("Baggage loading progress 37%", at.AddSeconds(1)));
    }

    // Both places that end a session clear it, and a banner only recorded (the baseline) counts as never said: GsxService needs
    // a window and a socket, so its source is read.
    [Fact]
    public void The_said_banner_ends_with_the_session_and_the_baseline_is_not_said()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Services", "GsxService.cs"));
        Assert.Equal(source.Split("_slotRotation.Clear();").Length, source.Split("_saidBanner.Clear();").Length);
        Assert.True(source.IndexOf("_saidBanner.Said(", StringComparison.Ordinal) >
                    source.IndexOf("first message of the session is recorded, not spoken", StringComparison.Ordinal));
    }

    // Boarding at OMDB, 2026-12-25: 2 %, 6 %, 54 % and 56 % were each said, as a cargo train's line stood between them, while the
    // typed announcer said "bags 50 percent." of its own ([GSX-26]).
    [Fact]
    public void A_progress_figure_that_moved_on_is_silent_with_other_lines_between()
    {
        var banner = new GsxSaidBanner();
        var at = new DateTime(2026, 12, 25, 0, 24, 0, DateTimeKind.Utc);
        bool Said(string text)
        {
            at = at.AddSeconds(15);
            if (banner.Repeats(text, at)) return false;
            banner.Said(text, at);
            return true;
        }
        Assert.True(Said("Baggage loading progress 2%"));
        Assert.True(Said("Baggage loading in progress"));
        Assert.False(Said("Baggage loading progress 6%"));
        Assert.True(Said("Cargo train 3 of 4 on its way to the rear cargo door"));
        Assert.False(Said("Baggage loading progress 54%"));
        Assert.True(Said("40/286 passengers boarded"));          // another figure: its first one is said
        Assert.False(Said("Baggage loading progress 54%"));
        Assert.False(Said("Baggage loading progress 100%"));
        Assert.True(Said("Baggage loading complete"));
        Assert.True(Said("Baggage loading progress 4%"));        // lower: another boarding
        banner.Clear();
        Assert.True(Said("Baggage loading progress 60%"));       // another GSX session
    }

    [Fact]
    public void A_progress_figure_only_recorded_as_the_baseline_silences_nothing()
    {
        var banner = new GsxSaidBanner();
        var at = new DateTime(2026, 12, 25, 0, 24, 0, DateTimeKind.Utc);
        Assert.False(banner.Repeats("Baggage loading progress 37%", at));   // recorded, never told to Said
        Assert.False(banner.Repeats("Baggage loading progress 54%", at.AddSeconds(15)));
    }

    // The answer to Reload SimBrief holds two times, "1715/1735 UTC", and no figure out of a total: with a new plan, and with
    // the same one, it is said again (review of 2026-12-28; gsx.log has the line 14 times).
    [Theory]
    [InlineData("UAE 841 to OTHH - 1715/1735 UTC - 361 PAX - FUEL 14216 kgs")]
    [InlineData("UAE 841 to OTHH - 1715/1735 UTC - 298 PAX - FUEL 15100 kgs")]
    [InlineData("UAE 843 to OTHH - 2230/2255 UTC - 361 PAX - FUEL 14216 kgs")]
    public void The_simbrief_summary_is_said_each_time_it_comes(string later)
    {
        var banner = new GsxSaidBanner();
        var at = new DateTime(2026, 12, 26, 20, 39, 0, DateTimeKind.Utc);
        banner.Said("UAE 841 to OTHH - 1715/1735 UTC - 361 PAX - FUEL 14216 kgs", at);
        Assert.False(banner.Repeats(later, at.AddMinutes(7)));
    }

    [Fact]
    public void Only_the_first_banner_kept_silent_since_one_was_said_is_logged()
    {
        var banner = new GsxSaidBanner();
        Assert.Equal(new[] { true, false, false }, new[] { banner.FirstHushed(), banner.FirstHushed(), banner.FirstHushed() });
        banner.Said("Baggage loading complete", new DateTime(2026, 12, 25, 0, 24, 0, DateTimeKind.Utc));
        Assert.True(banner.FirstHushed());
    }
}
