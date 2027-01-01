using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350ReaderStatsTests
{
    private static readonly DateTime T0 = new(2026, 10, 30, 8, 0, 0, DateTimeKind.Utc);

    private static A350ReaderStats Fed()
    {
        var stats = new A350ReaderStats();
        stats.Taken(T0, 40);
        stats.Taken(T0.AddSeconds(1), 60);
        stats.Drew("EFIS", 0, 10, ok: true, tornTexts: 0);
        stats.Drew("MFD", 0, 30, ok: true, tornTexts: 2);
        stats.Drew("EFIS", 0, 20, ok: false, tornTexts: 0);
        stats.Retried();
        return stats;
    }

    private static string Line(Action<A350ReaderStats> feed)
    {
        var stats = new A350ReaderStats();
        stats.Taken(T0, 40);
        feed(stats);
        return stats.Due(T0.AddSeconds(60))!;
    }

    private static string LineOfOne(double milliseconds)
    {
        var stats = new A350ReaderStats();
        stats.Taken(T0, milliseconds);
        return stats.Due(T0.AddSeconds(60))!;
    }

    [Fact]
    public void A_retry_that_draws_is_counted() =>
        Assert.Contains(", 1 retried, 1 drew, 0 torn texts", Line(s => { s.Retried(); s.RetryDrew(); }));

    [Fact]
    public void A_retry_that_fails_again_is_counted_as_not_drawn() =>
        Assert.Contains(", 1 retried, 0 drew, 0 torn texts", Line(s => s.Retried()));

    [Fact]
    public void A_quiet_minute_reads_as_before() => Assert.Contains(", 0 retried, 0 torn texts", Line(_ => { }));

    [Fact]
    public void The_minute_line_starts_again_after_a_retry()
    {
        var stats = new A350ReaderStats();
        stats.Taken(T0, 40);
        stats.Retried();
        stats.RetryDrew();
        stats.Due(T0.AddSeconds(60));
        stats.Taken(T0.AddSeconds(61), 40);
        Assert.Contains(", 0 retried, 0 torn texts", stats.Due(T0.AddSeconds(122))!);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_minute_line_never_takes_the_pcs_formats(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var memory = new A350MachineMemory(SimCommit: 33L << 30, FreeCommit: 49L << 30, FreePhysical: 8L << 30, OwnCommit: 1L << 30);
            Assert.Contains("free commit 49.0 GB", Fed().Due(T0.AddMinutes(1), memory));
            Assert.Contains("1 readings, avg 1234 ms, max 1234 ms", LineOfOne(1234.4));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Nothing_is_due_before_a_minute_has_passed()
    {
        var stats = Fed();
        Assert.Null(stats.Due(T0.AddSeconds(59)));
    }

    [Fact]
    public void It_tells_when_a_line_is_due_without_taking_it()
    {
        var stats = Fed();
        Assert.False(stats.IsDue(T0.AddSeconds(59)));
        Assert.True(stats.IsDue(T0.AddSeconds(60)));
        Assert.NotNull(stats.Due(T0.AddSeconds(60)));
        Assert.False(stats.IsDue(T0.AddSeconds(60)));
    }

    [Fact]
    public void Nothing_is_due_with_nothing_to_say()
    {
        Assert.Null(new A350ReaderStats().Due(T0.AddHours(1)));
    }

    [Fact]
    public void The_minute_says_what_the_reader_did()
    {
        const string minute = "60 s: 2 readings, avg 50 ms, max 60 ms; 3 draws, avg 20 ms, max 30 ms (MFD#0); "
            + "1 failed (EFIS#0 1), 1 retried, 0 drew, 2 torn texts";
        Assert.Equal(minute, Fed().Due(T0.AddSeconds(60)));
        Assert.Equal(minute + "; the component's own words", Fed().Due(T0.AddSeconds(60), component: "the component's own words"));
    }

    [Fact]
    public void The_minute_says_what_the_machine_had_left()
    {
        var memory = new A350MachineMemory(SimCommit: 33L << 30, FreeCommit: 49L << 30, FreePhysical: 8L << 30, OwnCommit: 1L << 30);
        var line = Fed().Due(T0.AddSeconds(60), memory);
        Assert.EndsWith("; sim commit 33.0 GB, free commit 49.0 GB, free physical 8.0 GB, MSFSBA 1.0 GB", line);
    }

    [Fact]
    public void A_quiet_minute_says_no_failures()
    {
        var stats = new A350ReaderStats();
        stats.Taken(T0, 40);
        stats.Drew("CTR", 0, 5, ok: true, tornTexts: 0);
        Assert.Contains("; no failures", stats.Due(T0.AddMinutes(1)));
    }

    [Fact]
    public void After_a_line_the_counts_start_again()
    {
        var stats = Fed();
        stats.Due(T0.AddSeconds(60));
        Assert.Null(stats.Due(T0.AddSeconds(200)));
        stats.Taken(T0.AddSeconds(201), 70);
        Assert.Null(stats.Due(T0.AddSeconds(260)));
        Assert.StartsWith("60 s: 1 readings, avg 70 ms", stats.Due(T0.AddSeconds(261)));
    }

    [Fact]
    public void A_failure_is_logged_once_a_minute_per_display_and_error()
    {
        var stats = new A350ReaderStats();
        Assert.True(stats.LogFailure("EFIS", 0, "one error", T0));
        Assert.False(stats.LogFailure("EFIS", 0, "one error", T0.AddSeconds(59)));
        Assert.True(stats.LogFailure("EFIS", 0, "another", T0.AddSeconds(1)));
        Assert.True(stats.LogFailure("MFD", 0, "one error", T0.AddSeconds(2)));
        Assert.True(stats.LogFailure("EFIS", 0, "one error", T0.AddSeconds(60)));
    }

    [Fact]
    public void Distinct_failures_never_grow_without_end()
    {
        var stats = new A350ReaderStats();
        for (int n = 0; n < 1000; n++) stats.LogFailure("EFIS", 0, "error " + n, T0);
        Assert.True(stats.FailureKeys <= A350ReaderStats.MaxFailureKeys);
    }
}

public class A350SpeechTraceTests
{
    [Fact]
    public void The_announcer_tells_its_trace_what_it_drops()
    {
        using var announcer = new MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer(IntPtr.Zero) { Suppressed = true };
        var seen = new List<(string How, string Line)>();
        announcer.Trace = (how, line) => seen.Add((how, line));
        announcer.Announce("Flaps 1");
        announcer.AnnounceWithQueue("Gear down");
        announcer.Announce("");
        Assert.Equal(new[] { ("dropped", "Flaps 1"), ("dropped", "Gear down") }, seen);
    }
}
