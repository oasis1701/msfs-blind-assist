using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28's sim checks of 2026-11-26 (S5, ruling R26): the ND message call-out says no news from a flash, a power-up or the mode
/// knob. A message is said gone only once it has stayed away 5 s; after the captain's ND was dark, the first agreed pair of reads and
/// every change for 10 s after are taken silently; a change of the captain's ND mode makes the first agreed pair in the new mode a new
/// baseline. The clock is the test's: each read is half a second after the one before.
/// </summary>
public class A350NdMessageSettleTests
{
    private static readonly (string, string)[] None = Array.Empty<(string, string)>();
    private static readonly (string, string)[] Hdg = { ("HDG", "red") };
    private static readonly (string, string)[] Four =
    {
        ("HDG", "red"), ("MAP NOT AVAIL", "red"), ("TCAS", "amber"), ("NAV PRIMARY LOST", "amber"),
    };
    private static readonly (string, string)[] PlanDraws = { ("TCAS", "amber"), ("NAV PRIMARY LOST", "amber") };

    private const int ReadMs = 500;
    private const int RoseNav = 2, Plan = 4;   // the knob's positions (A350PanelLayout's NdModes)

    private long _now = 1_000_000;
    private readonly A350NdMessageCallout _c = new();

    /// <summary>Reads of <paramref name="drawn"/> every half second for <paramref name="ms"/>; every line said.</summary>
    private List<string> For(int ms, (string, string)[] drawn, int? mode = null)
    {
        var said = new List<string>();
        for (int t = 0; t < ms; t += ReadMs)
        {
            _now += ReadMs;
            said.AddRange(_c.Observe(drawn, settling: false, _now, mode).Select(l => l.Said));
        }
        return said;
    }

    [Fact]
    public void The_named_waits()
    {
        Assert.Equal(5000, A350NdMessageCallout.GoneAfterMs);
        Assert.Equal(20000, A350NdMessageCallout.BackFromDarkQuietMs);   // fix round 3: the start-up's flags and 12 s of flashing inside it
        Assert.Equal(5000, A350NdMessageCallout.ModeChangeQuietMs);
        Assert.Equal(30000, A350NdMessageCallout.UnheardGoesSilentlyMs);
    }

    [Fact]
    public void A_flag_flashing_three_seconds_on_and_off_for_twelve_seconds_says_nothing()
    {
        Assert.Empty(For(2000, Hdg));
        for (int i = 0; i < 2; i++)
        {
            Assert.Empty(For(3000, None));
            Assert.Empty(For(3000, Hdg));
        }
        Assert.Empty(For(10000, Hdg));
    }

    [Fact]
    public void A_message_away_for_six_seconds_is_said_gone_once_and_again_when_back()
    {
        // Standing past UnheardGoesSilentlyMs since the baseline took it (fix round 2), as HDG on the stand for minutes.
        Assert.Empty(For(31000, Hdg));
        var away = For(6000, None);
        Assert.Equal(new[] { "ND message gone: HDG" }, away);
        Assert.Equal(new[] { "ND message: HDG, red" }, For(2000, Hdg));
    }

    [Fact]
    public void Gone_is_said_once_it_has_stayed_away_five_seconds_not_before()
    {
        Assert.Empty(For(31000, Hdg));
        Assert.Empty(For(5000, None));   // away 4.5 s at its last read, counted from the first read without it
        Assert.Equal(new[] { "ND message gone: HDG" }, For(ReadMs, None));
    }

    [Fact]
    public void Back_from_dark_with_a_blank_screen_then_the_same_four_messages_says_nothing()
    {
        Assert.Empty(For(2000, Four));
        _c.Dark();
        _now += 60_000;   // dark a minute: nothing is read
        Assert.Empty(For(3000, None));
        Assert.Empty(For(4000, Four));
        // The flag flashes as the screen comes up, still inside the ten seconds.
        Assert.Empty(For(1500, Four.Skip(1).ToArray()));
        Assert.Empty(For(1500, Four));
        Assert.Empty(For(10000, Four));
    }

    // Review fix round 1: the flash after power returns runs past the quiet window's end (it comes after the blank start-up).
    [Fact]
    public void A_flash_straddling_the_quiet_windows_end_says_nothing()
    {
        Assert.Empty(For(2000, Four));
        _c.Dark();
        _now += 60_000;
        var noHdg = Four.Skip(1).ToArray();
        // No message 4.5 s, then HDG 1.5 s on and 1.5 s off to 28.5 s: an off phase agrees inside the 20 s window (18.5 to 19.5 s),
        // the next on phase agrees after it ends (20.5 s).
        var said = For(4500, None);
        for (int t = 4500; t < 28500; t += 3000)
        {
            said.AddRange(For(1500, Four));
            said.AddRange(For(1500, noHdg));
        }
        said.AddRange(For(10000, Four));
        Assert.Empty(said);
    }

    [Fact]
    public void Back_from_dark_a_message_more_after_twenty_five_seconds_is_said()
    {
        Assert.Empty(For(2000, Four));
        _c.Dark();
        _now += 60_000;
        Assert.Empty(For(25000, Four));   // past the 20 s window (fix round 3; 15 s before)
        var five = Four.Append(("NAV ACCUR DOWNGRADED", "amber")).ToArray();
        Assert.Equal(new[] { "ND message: NAV ACCUR DOWNGRADED, amber" }, For(2000, five));
    }

    // ---- Fix round 3: a powered ND that draws no text counts as dark (live 2026-11-26: about 45 s of nothing, then the flags, HDG
    // flashing about 12 s more) ----

    /// <summary>Reads of an ND that draws no text at all, every half second for <paramref name="ms"/>.</summary>
    private void Blank(int ms)
    {
        for (int t = 0; t < ms; t += ReadMs)
        {
            _now += ReadMs;
            _c.Blank();
        }
    }

    /// <summary>The power-up as measured: dark, the power back with 45 s of no text, then the four messages with HDG flashing 1.5 s
    /// on and off for 12 s; then steady.</summary>
    private List<string> PowerUp((string, string)[] after, int steadyMs)
    {
        _c.Dark();
        _now += 10_000;
        Blank(45_000);
        var noHdg = Four.Skip(1).ToArray();
        var said = new List<string>();
        for (int t = 0; t < 12_000; t += 3000)
        {
            said.AddRange(For(1500, Four));
            said.AddRange(For(1500, noHdg));
        }
        said.AddRange(For(steadyMs, after));
        return said;
    }

    [Fact]
    public void A_power_up_with_45_seconds_of_no_text_then_flashing_flags_says_nothing()
    {
        Assert.Empty(For(40000, Four));
        Assert.Empty(PowerUp(Four, 30000));
    }

    [Fact]
    public void A_message_more_25_seconds_after_the_first_text_is_said()
    {
        Assert.Empty(For(40000, Four));
        var five = Four.Append(("NAV ACCUR DOWNGRADED", "amber")).ToArray();
        // 12 s of flashing, 13 s steady: 25 s after the first text the fifth message appears.
        var said = PowerUp(Four, 13000);
        Assert.Empty(said);
        Assert.Equal(new[] { "ND message: NAV ACCUR DOWNGRADED, amber" }, For(2000, five));
    }

    // A lit ND that loses all its text for one read (a torn read) is no dark screen: that read is skipped, no window starts, so a real
    // message right after it is said as soon as two reads agree. Two blank reads in a row are dark.
    [Fact]
    public void One_blank_read_starts_no_window()
    {
        Assert.Empty(For(40000, Four));
        _now += ReadMs;
        _c.Blank();
        var five = Four.Append(("NAV ACCUR DOWNGRADED", "amber")).ToArray();
        Assert.Equal(new[] { "ND message: NAV ACCUR DOWNGRADED, amber" }, For(1000, five));
    }

    [Fact]
    public void Two_blank_reads_in_a_row_are_dark()
    {
        Assert.Empty(For(40000, Four));
        Blank(1000);
        var five = Four.Append(("NAV ACCUR DOWNGRADED", "amber")).ToArray();
        Assert.Empty(For(19000, five));   // back from dark: inside the window, taken silently
    }

    /// <summary>Reads with the ND still drawing the old mode's frame for 1.5 s after the knob, as measured live 2026-11-26 (the cached
    /// knob leads the redraw), then the new mode's frame for <paramref name="ms"/>.</summary>
    private List<string> Turn(int toMode, (string, string)[] oldFrame, (string, string)[] newFrame, int ms)
    {
        var said = For(1500, oldFrame, toMode);
        said.AddRange(For(ms, newFrame, toMode));
        return said;
    }

    [Fact]
    public void Rose_nav_to_plan_and_back_with_the_redraw_lagging_the_knob_says_nothing()
    {
        Assert.Empty(For(40000, Four, RoseNav));   // standing for good: a real "gone" would be said
        for (int round = 0; round < 3; round++)
        {
            Assert.Empty(Turn(Plan, Four, PlanDraws, 7000));
            Assert.Empty(Turn(RoseNav, PlanDraws, Four, 7000));
        }
        // Standing again past the 30 s, a real gone is still said.
        Assert.Empty(For(31000, Four, RoseNav));
        Assert.Equal(new[] { "ND message gone: HDG" }, For(6000, Four.Skip(1).ToArray(), RoseNav));
    }

    [Fact]
    public void Plan_and_back_within_four_seconds_says_nothing()
    {
        Assert.Empty(For(40000, Four, RoseNav));
        Assert.Empty(Turn(Plan, Four, PlanDraws, 1000));
        Assert.Empty(Turn(RoseNav, PlanDraws, Four, 10000));
    }

    [Fact]
    public void A_message_taken_in_a_mode_window_that_goes_soon_after_says_nothing()
    {
        Assert.Empty(For(40000, PlanDraws, Plan));
        var more = PlanDraws.Append(("NAV ACCUR DOWNGRADED", "amber")).ToArray();
        // Knob to Arc (3): the message appears 2 s in, inside the window; leaves 2 s after the window ended.
        var said = For(2000, PlanDraws, 3);
        said.AddRange(For(5000, more, 3));
        said.AddRange(For(10000, PlanDraws, 3));
        Assert.Empty(said);
    }

    [Theory]
    [InlineData(29000, false)]   // taken silently, gone within 30 s of it: never heard, never said gone
    [InlineData(31000, true)]    // standing past 30 s: its going is said
    public void A_message_never_heard_counts_as_standing_after_thirty_seconds(int standsMs, bool saidGone)
    {
        Assert.Empty(For(ReadMs * 2, Hdg));   // the baseline takes it silently
        Assert.Empty(For(standsMs - ReadMs * 2, Hdg));
        var away = For(6000, None);
        Assert.Equal(saidGone ? new[] { "ND message gone: HDG" } : Array.Empty<string>(), away);
    }

    [Fact]
    public void A_new_message_six_seconds_after_a_mode_change_is_said()
    {
        Assert.Empty(For(40000, Four, RoseNav));
        Assert.Empty(Turn(Plan, Four, PlanDraws, 4000));   // 5.5 s since the knob
        _now += 500;
        var more = PlanDraws.Prepend(("TERR AHEAD", "red")).ToArray();   // a red text the tests' frames never drew
        var said = new List<(string Said, bool Red)>();
        for (int t = 0; t < 2000; t += ReadMs)
        {
            _now += ReadMs;
            said.AddRange(_c.Observe(more, settling: false, _now, Plan));
        }
        Assert.Equal(new[] { ("ND message: TERR AHEAD, red", true) }, said);
    }

    [Fact]
    public void An_unread_mode_is_no_change()
    {
        Assert.Empty(For(2000, Four, RoseNav));
        Assert.Empty(For(2000, Four));
        Assert.Equal(new[] { "ND message: WXR INOP, amber" }, For(2000, Four.Append(("WXR INOP", "amber")).ToArray(), RoseNav));
    }

    // ---- The definition: the dark screen and the mode knob it reads ----

    private sealed class Rig
    {
        public double? Power = 1, Mode = RoseNav;
        public readonly List<string> Said = new();
        public readonly IniBuildsA350Definition Def = new();
        private long _clock = 1_000_000;   // the definition's own clock, the call-out's time

        public Rig()
        {
            Def.Cached = (_, key) => key == "A350_EFIS_MODE_LEFT" ? Mode : null;
            Def.Clock = () => _clock;
            Def.Attach(new SimConnectManager(IntPtr.Zero));
            // In the air: on the ground the ND's messages are quiet since 2026-11-26 (A350NdMessageGroundTests).
            Def.ProcessSimVarUpdate("SIM_ON_GROUND", 0, new SpeechCapture());
        }

        public void For(int ms, A350DrawCapture capture)
        {
            for (int t = 0; t < ms; t += ReadMs)
            {
                _clock += ReadMs;
                // The draw's wall-clock time stands still: the call-out reads the definition's monotonic clock (review fix round 1).
                Def.ObserveCaptainNd(capture, new DateTime(2026, 11, 26, 15, 0, 0, DateTimeKind.Utc), settling: false, _ => false, Said.Add, Said.Add,
                    ndDark: Power is < 0.5);   // plan v2-01: the ND's reading this tick says it is dark
            }
        }
    }

    /// <summary>The captain's ND's own capture while the IRS aligns (2.0.0, plan v2-04 Task 5).</summary>
    private static A350DrawCapture Aligning() => A350Fixtures.OwnOf("v2_pfd_cpt_aligning.json", "ND")!;

    private static A350DrawCapture Quiet()
    {
        var cap = Aligning();
        return cap with { Texts = cap.Texts.Where(t => t.ColourName is not ("red" or "amber")).ToList() };
    }

    /// <summary>The aligning ND drawing nothing yet: its own capture with no text (the unit's PFD beside it never counts: it is
    /// another display's capture).</summary>
    private static A350DrawCapture NoNdText() => Aligning() with { Texts = Array.Empty<DrawnText>() };

    // Fix round 3: whether a lit ND draws text is the ND's own capture alone; every 2.0.0 capture of a lit ND draws some, in every
    // mode, on both sides (plan v2-04 Task 5: the ND's captures and the flight's, each ND read from its own capture).
    [Fact]
    public void A_lit_nd_draws_text_and_a_starting_one_none()
    {
        Assert.False(A350GroundDisplays.NdDrawsText(NoNdText()));
        // Every 2.0.0 capture of a unit (the v2_units_ files are the units' states, no draw).
        var lit = Directory.GetFiles(A350Fixtures.Dir, "v2_*.json").Select(Path.GetFileName)
            .Where(f => !f!.StartsWith("v2_units_", StringComparison.Ordinal))
            .Where(f => A350Fixtures.OwnOf(f!, "ND") is { } nd && !A350UnitSplit.DrewNothing(nd)).ToList();
        Assert.True(lit.Count > 50, $"{lit.Count} captures of a lit ND");
        Assert.Contains("v2_nd_fo_arc_20.json", lit);
        foreach (var file in lit)
            Assert.True(A350GroundDisplays.NdDrawsText(A350Fixtures.OwnOf(file!, "ND")!), file);
    }

    [Fact]
    public void The_definition_takes_a_power_up_and_the_mode_knob_silently()
    {
        var rig = new Rig();
        var aligning = Aligning();
        rig.For(2000, aligning);
        Assert.Empty(rig.Said);

        rig.Power = 0;
        rig.For(5000, Quiet());
        rig.Power = 1;
        rig.For(45000, NoNdText()); // a powered ND still starting draws nothing for about 45 s (live 2026-11-26)
        rig.For(8000, aligning);
        Assert.Empty(rig.Said);

        // The knob turned, the ND still drawing the old frame 1.5 s (measured live): nothing either way.
        rig.Mode = Plan;
        rig.For(1500, aligning);
        rig.For(8000, Quiet());
        rig.Mode = RoseNav;
        rig.For(1500, Quiet());
        rig.For(8000, aligning);
        Assert.Empty(rig.Said);

        // Standing past 30 s, a message away for good is still said gone, late.
        rig.For(31000, aligning);
        rig.For(6000, Quiet());
        Assert.Equal(new[] { "ND message gone: HDG", "ND message gone: MAP NOT AVAIL", "ND message gone: NAV ACCUR DOWNGRADED", "ND message gone: TCAS" },
            rig.Said.Order(StringComparer.Ordinal));
    }
}
