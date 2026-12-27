using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Live 2026-10-28 every reading failed for many minutes and the displays simply went quiet: the FMA
// call-outs, the ECAM, the MFD window. A few failed draws in a row are normal; when a display's draws have failed for
// ten seconds the pilot is told once which display it is, and told again once it reads steadily.
public class A350ReadHealthTests
{
    private static readonly DateTime T0 = new(2026, 10, 28, 18, 0, 0, DateTimeKind.Utc);
    private const string PfdGone = "A350 captain PFD cannot be read at the moment";

    /// <summary>A quick draw (it ends as it starts) of <paramref name="gauge"/> at <paramref name="s"/> seconds.</summary>
    private static string? Draw(A350ReadHealth health, string gauge, int index, bool ok, int s) =>
        health.Report(gauge, index, ok, T0.AddSeconds(s), T0.AddSeconds(s));

    /// <summary>A quick read of the captain's PFD at <paramref name="s"/> seconds.</summary>
    private static string? At(A350ReadHealth health, bool ok, int s) => Screen(health, A350Screen.CaptainPfd, ok, s);

    /// <summary>A quick read of <paramref name="screen"/> at <paramref name="s"/> seconds.</summary>
    private static string? Screen(A350ReadHealth health, A350Screen screen, bool ok, int s) =>
        health.Report(screen, ok, T0.AddSeconds(s), T0.AddSeconds(s));

    /// <summary>The captain's PFD failing every second from <paramref name="from"/> to <paramref name="to"/> seconds.</summary>
    private static void Fail(A350ReadHealth health, int from, int to)
    {
        for (int s = from; s < to; s++)
            At(health, false, s);
    }

    [Fact]
    public void A_few_failed_draws_say_nothing()
    {
        var health = new A350ReadHealth();
        Assert.Null(At(health, false, 0));
        Assert.Null(At(health, false, 5));
    }

    [Fact]
    public void Draws_failing_for_ten_seconds_are_said_once()
    {
        var health = new A350ReadHealth();
        Fail(health, 0, 10);
        Assert.Equal(PfdGone, At(health, false, 10));
        Assert.Null(At(health, false, 11));
    }

    // Review 2026-10-28: one good draw among failures said "readable again", and the next failures "cannot be read"
    // again, over and over. A display reads again once three of its draws in a row are good.
    [Fact]
    public void A_display_reads_again_after_three_good_draws_in_a_row()
    {
        var health = new A350ReadHealth();
        Fail(health, 0, 11);
        Assert.Null(At(health, true, 11));
        Assert.Null(At(health, false, 12));   // a lone good draw: still unreadable, nothing said
        Assert.Null(At(health, true, 13));
        Assert.Null(At(health, true, 14));
        Assert.Equal("A350 captain PFD readable again", At(health, true, 15));
        Assert.Null(At(health, true, 16));
    }

    [Fact]
    public void A_good_draw_starts_the_ten_seconds_again()
    {
        var health = new A350ReadHealth();
        Fail(health, 0, 5);
        Assert.Null(At(health, true, 5));
        Fail(health, 6, 16);
        Assert.Equal(PfdGone, At(health, false, 16));
    }

    // Review 2026-10-28: a pause in the draws (no A350 found while a flight loads, no window asking) kept the first
    // failure's time, so the first torn draw after it said "cannot be read" at once. A pause starts the window again.
    [Fact]
    public void A_pause_in_the_draws_starts_the_ten_seconds_again()
    {
        var health = new A350ReadHealth();
        At(health, false, 0);
        Assert.Null(At(health, false, 60));
        Fail(health, 61, 70);
        Assert.Equal(PfdGone, At(health, false, 70));
    }

    // Live 2026-10-28: one draw took 5 to 9 seconds and every one failed for a minute,
    // yet nothing was said, because each gap between two draws' ends was longer than the pause. A pause is time with
    // no draw running: from one draw's end to the next one's start. Told on the third failed draw (three in a row as well
    // as the ten seconds, final review 2026-10-30).
    [Fact]
    public void Slow_draws_back_to_back_are_not_a_pause()
    {
        var health = new A350ReadHealth();
        Assert.Null(health.Report(A350Screen.CaptainPfd, false, T0, T0.AddSeconds(8)));
        Assert.Null(health.Report(A350Screen.CaptainPfd, false, T0.AddSeconds(8), T0.AddSeconds(16)));
        Assert.Equal(PfdGone, health.Report(A350Screen.CaptainPfd, false, T0.AddSeconds(16), T0.AddSeconds(24)));
    }

    // Live 2026-10-28 the E/WD read on some draws while the PFD, ND and MFD never did. With one health for every
    // display, each E/WD read started the ten seconds again, so nothing was said while the PFD was gone.
    [Fact]
    public void A_display_that_reads_does_not_hide_one_that_cannot()
    {
        var health = new A350ReadHealth();
        for (int s = 0; s < 10; s++)
        {
            Assert.Null(At(health, false, s));
            Assert.Null(Screen(health, A350Screen.EngineWarning, true, s));
        }
        Assert.Equal(PfdGone, At(health, false, 10));
    }

    // The PFD monitor draws the other displays in turn, so one of them may come round only every half minute while
    // the reader never stops drawing: that is no pause.
    [Fact]
    public void A_display_drawn_rarely_while_others_are_drawn_is_not_paused()
    {
        var health = new A350ReadHealth();
        Assert.Null(Draw(health, "RMP", 1, false, 0));
        for (int s = 1; s < 30; s++)
        {
            At(health, true, s);
            if (s == 15) Assert.Null(Draw(health, "RMP", 1, false, s));
        }
        Assert.Equal("A350 RMP 2 display cannot be read at the moment", Draw(health, "RMP", 1, false, 30));
    }

    [Theory]
    [InlineData("FCU", 0, "FCU display")]
    [InlineData("RMP", 0, "RMP 1 display")]
    [InlineData("RMP", 2, "RMP 3 display")]
    [InlineData("SFD", 0, "standby flight display")]
    [InlineData("SND", 0, "standby navigation display")]
    [InlineData("BAT", 0, "BAT display")]
    [InlineData("REFUEL_PANEL", 0, "refuel panel display")]
    public void Each_display_is_named_as_the_pilot_knows_it(string gauge, int index, string name)
    {
        Assert.Equal($"A350 {name} cannot be read at the moment", A350DisplayStatus.Unreadable(gauge, index));
        Assert.Equal($"A350 {name} readable again", A350DisplayStatus.Readable(gauge, index));
    }

    // A display added to the reader without a name would be spoken by its gauge's code name.
    [Fact]
    public void Every_display_drawn_has_a_name()
    {
        var drawn = IniBuildsA350Definition.DisplayPanels.Where(d => d.Gauge != null).Select(d => (Gauge: d.Gauge!, d.Index))
            .Concat(A350PfdMonitor.Others).Concat(A350PfdMonitor.Quiet).Where(g => !A350DisplayService.UnitGauges.Contains(g.Gauge)).Distinct();
        foreach (var (gauge, index) in drawn)
            Assert.NotEqual(gauge, A350DisplayStatus.NameOf(gauge, index));
    }

    // The display units' screens are named as the pilot knows them, in the sentences the gauges' had.
    [Theory]
    [InlineData(A350Screen.CaptainPfd, "captain PFD")]
    [InlineData(A350Screen.CaptainNd, "captain ND")]
    [InlineData(A350Screen.FirstOfficerPfd, "first officer PFD")]
    [InlineData(A350Screen.FirstOfficerNd, "first officer ND")]
    [InlineData(A350Screen.EngineWarning, "E/WD")]
    [InlineData(A350Screen.SystemDisplay, "SD")]
    [InlineData(A350Screen.CaptainMfd, "captain MFD")]
    [InlineData(A350Screen.FirstOfficerMfd, "first officer MFD")]
    [InlineData(A350Screen.CaptainOis, "captain OIS")]
    [InlineData(A350Screen.FirstOfficerOis, "first officer OIS")]
    [InlineData(A350Screen.CaptainOuterMfd, "captain outer MFD")]
    [InlineData(A350Screen.FirstOfficerOuterMfd, "first officer outer MFD")]
    public void Each_screen_is_named_as_the_pilot_knows_it(A350Screen screen, string name)
    {
        Assert.Equal($"A350 {name} cannot be read at the moment", A350DisplayStatus.Unreadable(screen));
        Assert.Equal($"A350 {name} readable again", A350DisplayStatus.Readable(screen));
    }

    [Fact]
    public void Every_screen_has_a_name()
    {
        foreach (var screen in Enum.GetValues<A350Screen>())
            Assert.DoesNotContain(screen.ToString(), A350DisplayStatus.NameOf(screen));
    }

    // The three gauges that are display units now are no gauges: their screens carry the sentences.
    [Theory]
    [InlineData("EFIS", 0)]
    [InlineData("CTR", 0)]
    [InlineData("MFD", 0)]
    public void The_unit_gauges_have_no_name_left(string gauge, int index) =>
        Assert.Equal(gauge, A350DisplayStatus.NameOf(gauge, index));

    // Screens and gauges are counted apart: a screen failing for ten seconds is told once, each screen by itself, and a
    // gauge of the same index never hides it.
    [Fact]
    public void A_screen_failing_for_ten_seconds_is_said_once_and_again_when_it_reads()
    {
        var health = new A350ReadHealth();
        for (int s = 0; s < 10; s++)
        {
            Assert.Null(Screen(health, A350Screen.CaptainNd, false, s));
            Assert.Null(Screen(health, A350Screen.CaptainPfd, true, s));
            Assert.Null(Draw(health, "RMP", 0, true, s));
        }
        Assert.Equal("A350 captain ND cannot be read at the moment", Screen(health, A350Screen.CaptainNd, false, 10));
        Assert.Null(Screen(health, A350Screen.CaptainNd, false, 11));
        Assert.Null(Screen(health, A350Screen.CaptainNd, true, 12));
        Assert.Null(Screen(health, A350Screen.CaptainNd, true, 13));
        Assert.Equal("A350 captain ND readable again", Screen(health, A350Screen.CaptainNd, true, 14));
    }

    // Final review 2026-10-30: a display drawn only every 15 s (a quiet display nobody reads) failed twice, 15 s apart, and
    // was said unreadable, though a few failed draws in a row are normal; three failed draws are needed as well as the time.
    [Fact]
    public void Two_failed_draws_far_apart_are_not_yet_unreadable()
    {
        var health = new A350ReadHealth();
        Assert.Null(Screen(health, A350Screen.FirstOfficerPfd, false, 0));
        for (int s = 1; s < 15; s++) At(health, true, s);
        Assert.Null(Screen(health, A350Screen.FirstOfficerPfd, false, 15));
        for (int s = 16; s < 30; s++) At(health, true, s);
        Assert.Equal("A350 first officer PFD cannot be read at the moment", Screen(health, A350Screen.FirstOfficerPfd, false, 30));
    }

    // Every screen of one read failing together is one sentence, not one for each; a screen failing alone keeps its own.
    [Fact]
    public void Screens_failing_together_are_one_sentence()
    {
        var health = new A350ReadHealth();
        var two = new[] { A350Screen.CaptainPfd, A350Screen.CaptainNd };
        IReadOnlyList<string> Reads(bool pfd, bool nd, int s) =>
            health.ReportScreens(new[] { (two[0], pfd), (two[1], nd) }, T0.AddSeconds(s), T0.AddSeconds(s));
        for (int s = 0; s < 10; s++) Assert.Empty(Reads(false, false, s));
        Assert.Equal(new[] { "A350 displays cannot be read at the moment" }, Reads(false, false, 10));
        Assert.Empty(Reads(false, false, 11));
        Assert.Empty(Reads(true, true, 12));
        Assert.Empty(Reads(true, true, 13));
        Assert.Equal(new[] { "A350 displays readable again" }, Reads(true, true, 14));
        // One alone: its own line.
        for (int s = 15; s < 25; s++) Assert.Empty(Reads(false, true, s));
        Assert.Equal(new[] { "A350 captain PFD cannot be read at the moment" }, Reads(false, true, 25));
        // One screen asked for: its own line too, never "displays".
        var solo = new A350ReadHealth();
        for (int s = 0; s < 10; s++) solo.ReportScreens(new[] { (A350Screen.CaptainNd, false) }, T0.AddSeconds(s), T0.AddSeconds(s));
        Assert.Equal(new[] { "A350 captain ND cannot be read at the moment" },
            solo.ReportScreens(new[] { (A350Screen.CaptainNd, false) }, T0.AddSeconds(10), T0.AddSeconds(10)));
    }}
