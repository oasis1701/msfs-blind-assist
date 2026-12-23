using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The ATC message light as a reminder (the owner, 2026-12-21): said as it comes on, again every 15 seconds while it
/// flashes or stays lit, and "off" once when it has stayed dark. The flash is the one measured on the owner's flight of
/// 2026-12-20, as the once-a-second read delivers it: lit 2 to 3 s, dark 3 s (2.0 to 3.5 s over 107 dark phases).</summary>
public class A350LampReminderTests
{
    private const string Light = "ATC message light";

    /// <summary>Runs the light from <paramref name="from"/> to <paramref name="to"/> (ms), a batch end every second, flashing lit
    /// <paramref name="litMs"/> and dark <paramref name="darkMs"/>, and returns what was said, each with its time in seconds.</summary>
    private static List<string> Flash(A350LampReminder reminder, long from, long to, int litMs = 2000, int darkMs = 3000)
    {
        var said = new List<string>();
        for (long t = from; t <= to; t += 1000)
        {
            long phase = (t - from) % (litMs + darkMs);
            if (phase == 0) reminder.Turn(Light, on: true, t);
            else if (phase == litMs) reminder.Turn(Light, on: false, t);
            if (reminder.Due(t) is { } sentence) said.Add($"{t / 1000}: {sentence}");
        }
        return said;
    }

    [Fact]
    public void The_light_is_said_at_once_and_again_every_15_seconds_while_it_flashes()
    {
        var reminder = new A350LampReminder();
        // Lit at 0, 5, 10, 15 ...: the repeat due at 15 s finds it lit; no "off" is ever said between the flashes.
        Assert.Equal(new[] { "0: ATC message light on", "15: ATC message light on", "30: ATC message light on", "45: ATC message light on" },
            Flash(reminder, 0, 46_000));
    }

    // A repeat falling in a dark phase waits for the light to be read lit again: a flash cannot be told from an answer for a
    // few seconds, and "on" must not be said after the pilot put the light out.
    [Fact]
    public void A_repeat_that_falls_due_while_the_light_is_dark_waits_until_it_is_lit_again()
    {
        var reminder = new A350LampReminder();
        // Lit 3 s, dark 3 s: lit at 0, 6, 12, 18 ...; 15 s falls in the dark phase 15 to 18.
        Assert.Equal(new[] { "0: ATC message light on", "18: ATC message light on", "36: ATC message light on" },
            Flash(reminder, 0, 40_000, litMs: 3000, darkMs: 3000));
    }

    [Fact]
    public void It_is_off_once_it_has_stayed_dark_6_seconds()
    {
        var reminder = new A350LampReminder();
        Assert.Equal(new[] { "0: ATC message light on" }, Flash(reminder, 0, 11_000));   // lit again at 10
        reminder.Turn(Light, on: false, 12_000);                                        // the message is answered
        Assert.Null(reminder.Due(15_000));                                              // a repeat is due, the light is dark
        Assert.Null(reminder.Due(12_000 + A350LampReminder.OffHoldMs - 1));
        Assert.Equal("ATC message light off", reminder.Due(12_000 + A350LampReminder.OffHoldMs));
        Assert.Null(reminder.Due(40_000));                                              // said once, and no repeat after it
        Assert.Null(reminder.Due(100_000));
        // The next message: said at once again.
        reminder.Turn(Light, on: true, 200_000);
        Assert.Equal("ATC message light on", reminder.Due(200_000));
    }

    [Theory]
    [InlineData(1970)]
    [InlineData(3000)]
    [InlineData(3510)]   // the longest dark phase measured
    [InlineData(5999)]
    public void A_dark_phase_of_a_flash_is_no_off(int darkMs)
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0);
        Assert.Equal("ATC message light on", reminder.Due(0));
        reminder.Turn(Light, on: false, 2000);
        Assert.Null(reminder.Due(2000 + darkMs));
        reminder.Turn(Light, on: true, 2000 + darkMs);
        Assert.Null(reminder.Due(2000 + darkMs));          // lit again: the same message, no second "on" before its time
        Assert.Null(reminder.Due(2000 + darkMs + 6000));   // and no "off" for the dark phase that ended
    }

    [Fact]
    public void A_light_that_stays_lit_is_repeated_too()
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0);
        var said = new List<string>();
        for (long t = 0; t <= 31_000; t += 1000)
            if (reminder.Due(t) is { } sentence) said.Add($"{t / 1000}: {sentence}");
        Assert.Equal(new[] { "0: ATC message light on", "15: ATC message light on", "30: ATC message light on" }, said);
    }

    // The pilot's own press of the ATC MSG button puts the light out: the screen reader said the press, so no "off" is said,
    // and nothing after it.
    [Fact]
    public void A_quiet_off_ends_the_reminder_unheard()
    {
        var reminder = new A350LampReminder();
        Assert.Equal(new[] { "0: ATC message light on" }, Flash(reminder, 0, 11_000));
        reminder.Turn(Light, on: false, 12_000, quiet: true);
        for (long t = 12_000; t <= 60_000; t += 1000)
            Assert.Null(reminder.Due(t));
    }

    // A flash's dark phase after a quiet off is still a flash: the light lit again keeps reminding, and a later off that is
    // not the pilot's own is said.
    [Fact]
    public void A_quiet_off_that_was_only_a_flash_does_not_silence_the_next_off()
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0);
        Assert.Equal("ATC message light on", reminder.Due(0));
        reminder.Turn(Light, on: false, 2000, quiet: true);
        reminder.Turn(Light, on: true, 5000);
        reminder.Turn(Light, on: false, 7000);
        Assert.Equal("ATC message light off", reminder.Due(7000 + A350LampReminder.OffHoldMs));
    }

    // Review of PR 392: the pilot answers a message a second after it was said, and the next one lights the light 3 seconds later.
    // It counted as the first message's flash, so it was said only at the first one's 15 second repeat.
    [Fact]
    public void A_light_that_comes_back_after_the_pilots_own_press_is_said_at_once()
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0);
        Assert.Equal("ATC message light on", reminder.Due(0));
        reminder.Turn(Light, on: false, 1000, quiet: true);
        Assert.Null(reminder.Due(3000));
        reminder.Turn(Light, on: true, 4000);
        Assert.Equal("ATC message light on", reminder.Due(4000));
        // From here it reminds as any light does: its flashes are no news, its repeat counts from this sentence.
        reminder.Turn(Light, on: false, 6000);
        reminder.Turn(Light, on: true, 9000);
        Assert.Null(reminder.Due(9000));
        Assert.Null(reminder.Due(4000 + A350LampReminder.RepeatMs - 1));
        Assert.Equal("ATC message light on", reminder.Due(4000 + A350LampReminder.RepeatMs));
    }

    // A light found lit with nothing to be said for it (a flight just loaded): not said then, but a message still waits, so it
    // is said once the interval has passed.
    [Fact]
    public void A_quiet_on_is_not_said_at_once_but_reminds_after_the_interval()
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0, quiet: true);
        Assert.Null(reminder.Due(0));
        Assert.Null(reminder.Due(A350LampReminder.RepeatMs - 1));
        Assert.Equal("ATC message light on", reminder.Due(A350LampReminder.RepeatMs));
    }

    [Fact]
    public void Reset_forgets_the_light()
    {
        var reminder = new A350LampReminder();
        reminder.Turn(Light, on: true, 0);
        reminder.Reset();
        Assert.Null(reminder.Due(0));
        Assert.Null(reminder.Due(60_000));
        reminder.Turn(Light, on: false, 61_000);   // an off with no light known: nothing to say
        Assert.Null(reminder.Due(61_000 + A350LampReminder.OffHoldMs));
    }

    [Fact]
    public void The_interval_is_15_seconds_and_the_off_wait_is_longer_than_any_measured_dark_phase()
    {
        Assert.Equal(15_000, A350LampReminder.RepeatMs);
        Assert.True(A350LampReminder.OffHoldMs > 3510 + 1000);   // the longest dark phase and one late once-a-second read
    }
}
