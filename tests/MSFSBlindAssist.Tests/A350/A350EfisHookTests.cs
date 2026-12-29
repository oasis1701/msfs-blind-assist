using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The display monitor hands the captain's PFD and ND of each tick on to the aircraft definition (SourceDrawn), so the
// ND can be read in the background from them in a file of its own: once a tick, a good reading only, behind its own guard
// like every other reader, and told whether the call-outs are still settling after a flight load.
public class A350EfisHookTests
{
    private static readonly DateTime T0 = new(2026, 10, 31, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);

    /// <summary>These are not the PFD flags' tests: the unaligned capture also flags ATT and more.</summary>
    private static bool FlagsMuted(string key) => key == A350PfdFlagAnnouncer.MuteKey;

    private static A350PfdMonitor With(A350PfdMonitor m, Action<A350PfdMonitor> init)
    {
        init(m);
        return m;
    }

    /// <summary>A monitor's read of the screens that lights each with <paramref name="own"/>'s capture (null, or a capture that
    /// failed, is a reading that could not be made), or that could not read at all while <paramref name="canRead"/> says so.</summary>
    private static Func<A350Screen[], Task<IReadOnlyList<A350ScreenReading>?>> Lit(Func<A350Screen, A350DrawCapture?> own, Func<bool>? canRead = null) =>
        screens => Task.FromResult<IReadOnlyList<A350ScreenReading>?>(canRead?.Invoke() == false ? null : screens
            .Select(s => own(s) is { Ok: true } cap ? A350PfdMonitorTests.Lit(s, cap) : A350PfdMonitorTests.Failed(s)).ToList());

    // The captain's PFD is not the first screen of a tick when the E/WD is fed (the center upper unit's are), and the first officer's
    // PFD is read beside it: the hook is handed the captain's, once, with the time of the tick.
    [Fact]
    public async Task Each_good_captain_pfd_reading_is_handed_on_once()
    {
        var now = T0;
        const string ecam = "v2_ewd_gen1a_procedure.json";
        var engineWarning = A350Fixtures.OwnOf(ecam, A350Ewd.EngineWarningClass)!;
        var systemDisplay = A350Fixtures.OwnOf(ecam, A350Ewd.SystemDisplayClass)!;
        var captain = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground");
        var firstOfficer = A350PfdMonitorTests.Pfd("v2_pfd_fo_ground");
        var handed = new List<(A350DrawCapture Capture, DateTime At, bool Settling)>();
        var m = With(A350PfdMonitorTests.New(Lit(s => s switch
        {
            A350Screen.EngineWarning => engineWarning,
            A350Screen.SystemDisplay => systemDisplay,
            A350Screen.CaptainPfd => captain,
            A350Screen.FirstOfficerPfd => firstOfficer,
            _ => null,
        }), A350PfdMonitorTests.NoGauges, FlagsMuted, _ => { }, () => now), m =>
        {
            m.EcamDrawn = (_, _) => { };
            m.SourceDrawn = (pfd, _, at, settling) => handed.Add((pfd.Shown!.Capture, at, settling));
        });
        for (int tick = 1; tick <= 3; tick++)
        {
            await m.TickAsync();
            Assert.Equal(tick, handed.Count);   // once a tick, the first one too, which read the first officer's PFD as well
            now += Tick;
        }
        Assert.All(handed, h => Assert.Same(captain, h.Capture));   // the captain's PFD's own capture
        Assert.Equal(new[] { T0, T0 + Tick, T0 + Tick + Tick }, handed.Select(h => h.At));
        Assert.All(handed, h => Assert.False(h.Settling));
    }

    // A reading that failed (one torn across a frame), one the reader returned none for, and a tick it could not read at
    // all are no reading: the hook is handed nothing, and a good one after them is handed on, so the hook is wired.
    [Fact]
    public async Task A_failed_pfd_reading_is_not_handed_on()
    {
        var good = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground");
        var failed = good with { Error = "failed" };
        A350DrawCapture? captain = failed;
        bool canRead = true;
        var handed = new List<A350DrawCapture>();
        var m = With(A350PfdMonitorTests.New(Lit(s => s == A350Screen.CaptainPfd ? captain : null, () => canRead),
            A350PfdMonitorTests.NoGauges, FlagsMuted, _ => { }), m => m.SourceDrawn = (pfd, _, _, _) => handed.Add(pfd.Shown!.Capture));
        await m.TickAsync();
        captain = null;
        await m.TickAsync();
        canRead = false;
        captain = good;
        await m.TickAsync();
        Assert.Empty(handed);
        canRead = true;
        await m.TickAsync();
        Assert.Same(good, Assert.Single(handed));
    }

    // An aircraft switch disposes the monitor, perhaps in the middle of a tick's read: the read that ends after it is not handed on, as
    // nothing is said from it by the readers the monitor speaks for itself (final review, Minor 4).
    [Fact]
    public async Task A_read_that_ends_after_dispose_is_not_handed_on()
    {
        var captain = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground");
        var drawn = new TaskCompletionSource();
        drawn.SetResult();   // the first tick reads at once
        var handed = new List<A350DrawCapture>();
        var lit = Lit(s => s == A350Screen.CaptainPfd ? captain : null);
        var m = With(A350PfdMonitorTests.New(async screens =>
            {
                await drawn.Task;
                return await lit(screens);
            },
            A350PfdMonitorTests.NoGauges, FlagsMuted, _ => { }), m => m.SourceDrawn = (pfd, _, _, _) => handed.Add(pfd.Shown!.Capture));
        await m.TickAsync();
        Assert.Same(captain, Assert.Single(handed));   // the hook is wired
        drawn = new TaskCompletionSource();
        var tick = m.TickAsync();   // the next tick, still reading
        m.Dispose();                // the aircraft switch
        drawn.SetResult();
        await tick;
        Assert.Single(handed);
    }

    // Like every reader of a tick, the hook costs that read only when it throws: it is handed the next tick's reading as well,
    // and the E/WD's hand-over and the FMA read before it and the message line's read after it are untouched.
    [Fact]
    public async Task A_hook_that_throws_costs_only_its_own_read()
    {
        var unaligned = A350PfdMonitorTests.Pfd("v2_pfd_cpt_unaligned");
        var ground = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground");
        var posted = A350MfdFixtures.Own("v2_mfd_cl_menu");   // the captain's MFD's own capture, the message in its place
        var quiet = posted with { Texts = posted.Texts.Select(t => t.Text == "NAV ACCURACY UPGRADED" ? t with { Text = " " } : t).ToList() };
        var mfd = new Queue<A350DrawCapture>(new[] { quiet, quiet, posted, posted });
        int pfdReads = 0, hooked = 0, ecams = 0;
        var said = new List<string>();
        var m = With(A350PfdMonitorTests.New(Lit(s => s switch
        {
            A350Screen.CaptainPfd => pfdReads++ < 2 ? unaligned : ground,   // the FDs come on after two unaligned reads
            A350Screen.CaptainMfd => mfd.Count > 0 ? mfd.Dequeue() : null,
            _ => null,
        }), A350PfdMonitorTests.NoGauges, FlagsMuted, said.Add), m =>
        {
            m.EcamDrawn = (_, _) => ecams++;
            m.SourceDrawn = (_, _, _, _) => { hooked++; throw new InvalidOperationException("a torn ND"); };
        });
        int ticks = 0;
        for (; mfd.Count > 0 && ticks < 100; ticks++)
            await m.TickAsync();
        Assert.Empty(mfd);
        Assert.Equal(ticks, hooked);
        Assert.Equal(ticks, ecams);
        Assert.Equal(new[] { "FMA engagement: 1 FD 2, white", "NAV ACCURACY UPGRADED" }, said);
    }

    // The FMA read starts a loaded flight's settle window, so a reading handed on after it already says so: the flight's first
    // reading is settling, the window is open for SettleAfterLoad from it, and no load seen means nothing settles.
    [Fact]
    public async Task The_first_reading_after_a_flight_load_is_handed_on_as_settling()
    {
        var now = T0;
        var captain = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground");
        var settling = new List<bool>();
        var m = With(A350PfdMonitorTests.New(Lit(s => s == A350Screen.CaptainPfd ? captain : null), A350PfdMonitorTests.NoGauges,
            FlagsMuted, _ => { }, () => now), m => m.SourceDrawn = (_, _, _, s) => settling.Add(s));
        await m.TickAsync();   // no load seen yet
        m.Rebaseline();
        await m.TickAsync();   // the new flight's first reading
        now += A350EcamMonitor.SettleAfterLoad - Tick;
        await m.TickAsync();   // the last tick inside the window
        now += Tick;
        await m.TickAsync();   // the window is over
        Assert.Equal(new[] { false, true, true, false }, settling);
    }
}
