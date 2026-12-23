using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The display monitor (plan v2-01 Task 8): each tick it asks the display service for screens (the captain's side every tick, the
// first officer's while someone wants them) and for the gauges that are no display unit (RMP 1 and the SFD in turn, the quiet ones
// while read); each screen's latest reading is kept for its status display. The FMA reads the captain's PFD's own capture.
public class A350PfdMonitorTests
{
    /// <summary>A 2.0.0 unit capture's PFD, in its own coordinates: unaligned (no FMA), on the ground ("1 FD 2").</summary>
    internal static A350DrawCapture Pfd(string v2) => A350Fixtures.OwnOf(v2 + ".json", "PFD")!;

    /// <summary>A 2.0.0 unit capture's ND, in its own coordinates.</summary>
    internal static A350DrawCapture Nd(string v2) => A350Fixtures.OwnOf(v2 + ".json", "ND")!;

    /// <summary>The engine and warning display's own capture of a 2.0.0 center upper unit (an amber ELEC GEN 1A FAULT and its procedure).</summary>
    private static A350DrawCapture Ewd() => A350Fixtures.OwnOf("v2_ewd_gen1a_procedure.json", A350Ewd.EngineWarningClass)!;

    private static A350DrawCapture Sfd() => A350Fixtures.Capture("v2_sfd_ground.json");

    /// <summary>These are the FMA's tests: the unaligned capture also flags ATT and more, which A350PfdFlagTests say.</summary>
    private static bool FlagsMuted(string key) => key == A350PfdFlagAnnouncer.MuteKey;

    // ---- screens ----

    /// <summary>A lit screen on its home unit, its capture in its own coordinates.</summary>
    internal static A350ScreenReading Lit(A350Screen screen, A350DrawCapture capture) =>
        new(screen, new A350ShownDisplay(screen, A350UnitTables.HomeOf(screen), A350Half.Left, capture, 0, 0, 1), A350UnitState.On, false, null);

    internal static A350ScreenReading DarkReading(A350Screen screen) => new(screen, null, A350UnitState.Off, true, null);

    internal static A350ScreenReading Failed(A350Screen screen) =>
        new(screen, null, A350UnitState.Unknown, false, A350ScreenReading.Unreadable);

    /// <summary>A monitor's read that answers each screen it asks for with <paramref name="one"/> (null: one that could not be made).</summary>
    internal static Func<A350Screen[], Task<IReadOnlyList<A350ScreenReading>?>> Screens(Func<A350Screen, A350ScreenReading?> one) =>
        screens => Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => one(s) ?? Failed(s)).ToList());

    /// <summary>A monitor's draw of gauges that answers each display it asks for with <paramref name="one"/>.</summary>
    internal static Func<(string Gauge, int Index)[], Task<IReadOnlyList<A350DrawCapture?>?>> Each(Func<string, int, A350DrawCapture?> one) =>
        gauges => Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(gauges.Select(g => one(g.Gauge, g.Index)).ToList());

    internal static Func<(string Gauge, int Index)[], Task<IReadOnlyList<A350DrawCapture?>?>> NoGauges { get; } = Each((_, _) => null);

    /// <summary>The monitor's one read of a tick from a screens' read and a gauges' draw: null while the screens cannot be read.</summary>
    internal static Func<A350Screen[], (string Gauge, int Index)[], Task<A350TickRead?>> Both(
        Func<A350Screen[], Task<IReadOnlyList<A350ScreenReading>?>> screens, Func<(string Gauge, int Index)[], Task<IReadOnlyList<A350DrawCapture?>?>> gauges) =>
        async (asked, drawn) =>
        {
            if (await screens(asked) is not { } read) return null;
            var caps = await gauges(drawn);
            return new A350TickRead(read, caps ?? drawn.Select(_ => (A350DrawCapture?)null).ToList());
        };

    /// <summary>A monitor whose one read is <see cref="Both"/> of the two.</summary>
    internal static A350PfdMonitor New(Func<A350Screen[], Task<IReadOnlyList<A350ScreenReading>?>> screens,
        Func<(string Gauge, int Index)[], Task<IReadOnlyList<A350DrawCapture?>?>> gauges, Func<string, bool> muted, Action<string> speak,
        Func<DateTime>? now = null, Action<string>? speakNow = null) =>
        new A350PfdMonitor(Both(screens, gauges), muted, speak, now, speakNow);

    /// <summary>A monitor whose screens are each lit with the capture <paramref name="own"/> gives it (its own, in its own coordinates;
    /// null, or a capture that failed, is a reading that could not be made) and whose other gauges are drawn by
    /// <paramref name="gauges"/> (none by default).</summary>
    internal static A350PfdMonitor Showing(Func<A350Screen, A350DrawCapture?> own, Func<string, bool> muted, Action<string> speak,
        Func<DateTime>? now = null, Action<string>? speakNow = null, Func<string, int, A350DrawCapture?>? gauges = null) =>
        New(Screens(s => own(s) is { Ok: true } cap ? Lit(s, cap) : null), gauges is null ? NoGauges : Each(gauges), muted, speak, now, speakNow);

    private static A350PfdMonitor Monitor(Func<A350Screen[], Task<IReadOnlyList<A350ScreenReading>?>> read, Func<string, bool> muted, Action<string> speak,
        Func<DateTime>? now = null) => New(read, NoGauges, muted, speak, now);

    private static readonly A350Screen[] CaptainsSide =
        { A350Screen.CaptainPfd, A350Screen.CaptainNd, A350Screen.EngineWarning, A350Screen.SystemDisplay, A350Screen.CaptainMfd };

    [Fact]
    public async Task The_fma_speaks_when_the_flight_directors_come_on_and_each_side_is_kept()
    {
        var cpt = new Queue<A350DrawCapture>(new[] { Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_ground"), Pfd("v2_pfd_cpt_ground") });
        var fo = Lit(A350Screen.FirstOfficerPfd, Pfd("v2_pfd_fo_ground"));
        var said = new List<string>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? Lit(s, cpt.Dequeue()) : s == A350Screen.FirstOfficerPfd ? fo : null), FlagsMuted, said.Add);
        for (int i = 0; i < 4; i++) await m.TickAsync();
        Assert.Equal(new[] { "FMA engagement: 1 FD 2, white" }, said);
        Assert.Same(fo, m.Latest(A350Screen.FirstOfficerPfd));
        Assert.NotNull(m.Latest(A350Screen.CaptainPfd));
    }

    // Review 2026-10-29 (engine M2): a tick already drawing when the aircraft was switched spoke its FMA change after the
    // monitor was disposed. A tick that ends after Dispose says nothing.
    [Fact]
    public async Task A_tick_ending_after_dispose_says_nothing()
    {
        // An FMA change is taken on two agreeing reads: the FDs come on in the last live read and are confirmed by the held one.
        var cpt = new Queue<A350DrawCapture>(new[] { Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_ground") });
        var pending = new TaskCompletionSource<bool>();
        bool hold = false;
        var said = new List<string>();
        A350DrawCapture? held = null;
        var m = Monitor(async screens =>
        {
            if (hold) await pending.Task;
            var capture = hold ? held : cpt.Dequeue();
            return (IReadOnlyList<A350ScreenReading>?)screens.Select(s => s == A350Screen.CaptainPfd && capture != null ? Lit(s, capture) : Failed(s)).ToList();
        }, FlagsMuted, said.Add);
        await m.TickAsync();
        await m.TickAsync();   // the unaligned FMA, a baseline
        await m.TickAsync();   // the FDs first seen
        Assert.Empty(said);
        hold = true;
        held = Pfd("v2_pfd_cpt_ground");   // the FDs come on
        var tick = m.TickAsync();
        m.Dispose();
        pending.SetResult(true);
        await tick;
        Assert.Empty(said);
    }

    [Fact]
    public async Task A_muted_column_says_nothing()
    {
        var cpt = new Queue<A350DrawCapture>(new[] { Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_ground"), Pfd("v2_pfd_cpt_ground") });
        var said = new List<string>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? Lit(s, cpt.Dequeue()) : null),
            key => FlagsMuted(key) || key == A350FmaAnnouncer.KeyFor("engagement"), said.Add);
        for (int i = 0; i < 4; i++) await m.TickAsync();
        Assert.Empty(said);
    }

    // A read costs up to 650 ms (live 2026-10-28), and a tick that asked for its displays one by one made three or four of
    // them. A tick asks for the captain's side at once: one read, and the screens it reads are from one moment.
    [Fact]
    public async Task Each_tick_reads_the_five_captains_side_screens_in_one_read()
    {
        var asked = new List<A350Screen[]>();
        var m = New(screens =>
        {
            asked.Add(screens);
            return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(Failed).ToList());
        }, NoGauges, _ => false, _ => { });
        await m.TickAsync();
        await m.TickAsync();
        Assert.Equal(2, asked.Count);
        Assert.Equal(CaptainsSide, asked[0].Take(5));
        Assert.Equal(CaptainsSide, asked[1].Take(5));
        Assert.Equal(new[] { A350Screen.FirstOfficerPfd }, asked[0].Skip(5));   // the first officer's, in turn, to be kept
        Assert.Equal(new[] { A350Screen.FirstOfficerNd }, asked[1].Skip(5));
    }

    // A window or status display reads the first officer's screens now and then: while one is read (or pressed), it is read every
    // tick for WantedFor, and otherwise seldom, so its latest reading is never too old to show.
    [Fact]
    public async Task A_wanted_first_officers_screen_is_read_for_ten_seconds()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var asked = new List<A350Screen[]>();
        var m = New(screens =>
        {
            asked.Add(screens);
            return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => Lit(s, Pfd("v2_pfd_fo_ground"))).ToList());
        }, NoGauges, _ => false, _ => { }, () => now);
        Assert.Null(m.Latest(A350Screen.FirstOfficerMfd));   // asked at t0: wanted until t0 + WantedFor
        for (int t = 0; t < 40; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }   // 20 s
        Assert.All(asked.Take(20), a => Assert.Contains(A350Screen.FirstOfficerMfd, a));
        Assert.All(asked.Skip(20), a => Assert.DoesNotContain(A350Screen.FirstOfficerMfd, a));   // its next look is 15 s after its last
        Assert.NotNull(m.Latest(A350Screen.FirstOfficerMfd));
    }

    // The first officer's screens are read now and then while nobody reads them, so a window opening finds a reading.
    [Fact]
    public async Task The_first_officers_screens_are_read_seldom_while_nobody_reads_them()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var asked = new List<A350Screen[]>();
        var m = New(screens =>
        {
            asked.Add(screens);
            return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => Lit(s, Pfd("v2_pfd_fo_ground"))).ToList());
        }, NoGauges, _ => false, _ => { }, () => now);
        for (int t = 0; t < 40; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }   // 20 s
        foreach (var quiet in A350PfdMonitor.QuietScreens)
        {
            Assert.InRange(asked.Count(a => a.Contains(quiet)), 1, 2);
            Assert.NotNull(m.Latest(quiet));
        }
        Assert.All(CaptainsSide, s => Assert.Equal(40, asked.Count(a => a.Contains(s))));
    }

    [Fact]
    public async Task Latest_answers_by_screen()
    {
        var pfd = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        var nd = Lit(A350Screen.CaptainNd, Nd("v2_nd_cpt_arc_20"));
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? pfd : s == A350Screen.CaptainNd ? nd : null), _ => false, _ => { });
        Assert.Null(m.Latest(A350Screen.CaptainPfd));
        await m.TickAsync();
        Assert.Same(pfd, m.Latest(A350Screen.CaptainPfd));
        Assert.Same(nd, m.Latest(A350Screen.CaptainNd));
        Assert.Null(m.Latest(A350Screen.EngineWarning));   // read, but not readable: no reading
        Assert.Null(m.Latest(A350Screen.CaptainOis));      // never read
        Assert.Null(m.Latest("EFIS", 0));                   // the units' gauges are no gauges
    }

    // Review 2026-10-29 (readers I7): the latest reading was kept forever and read as current, so after the reader stopped the status
    // displays and the windows read the last flight's displays as live. A reading older than MaxAge is no reading; one that could not
    // be made (a torn one, a unit that failed, no reader at all) keeps the last until then.
    [Fact]
    public async Task A_reading_that_could_not_be_made_keeps_the_last_one_until_MaxAge()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var pfd = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        bool reads = true, ready = true;
        var m = New(screens => Task.FromResult<IReadOnlyList<A350ScreenReading>?>(ready
                ? screens.Select(s => reads && s == A350Screen.CaptainPfd ? pfd : Failed(s)).ToList() : null),
            NoGauges, _ => false, _ => { }, () => now);
        await m.TickAsync();
        reads = false;
        now += A350PfdMonitor.MaxAge;
        await m.TickAsync();
        Assert.Same(pfd, m.Latest(A350Screen.CaptainPfd));   // the torn reading
        ready = false;
        await m.TickAsync();
        Assert.Same(pfd, m.Latest(A350Screen.CaptainPfd));   // no reader
        now += TimeSpan.FromSeconds(1);
        Assert.Null(m.Latest(A350Screen.CaptainPfd));
    }

    // A screen that went dark is the news: a dark reading replaces the lit one it follows.
    [Fact]
    public async Task A_dark_reading_replaces_a_lit_one()
    {
        var lit = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        var dark = DarkReading(A350Screen.CaptainPfd);
        A350ScreenReading now = lit;
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? now : null), _ => false, _ => { });
        await m.TickAsync();
        Assert.Same(lit, m.Latest(A350Screen.CaptainPfd));
        now = dark;
        await m.TickAsync();
        Assert.Same(dark, m.Latest(A350Screen.CaptainPfd));
    }

    // Review 2026-10-29: the E/WD monitor took a full reading of its own every cycle (about 650 ms), beside the display
    // monitor's. Fed by the display monitor, the engine and warning display and the system display are read in the tick's own
    // reading and handed to the E/WD, whatever is read of them.
    [Fact]
    public async Task The_ecam_is_handed_its_two_screens_from_the_tick()
    {
        var ewd = Lit(A350Screen.EngineWarning, Ewd());
        var handed = new List<(A350ScreenReading? Ewd, A350ScreenReading? Sd)>();
        var m = Monitor(Screens(s => s == A350Screen.EngineWarning ? ewd : null), _ => false, _ => { });
        m.EcamDrawn = (e, s) => handed.Add((e, s));
        await m.TickAsync();
        var (gotEwd, gotSd) = Assert.Single(handed);
        Assert.Same(ewd, gotEwd);
        Assert.Null(gotSd);   // the system display could not be read this tick
    }

    // The captain's PFD and ND are handed on for the ND's background reads: once a tick, when the PFD was read, with the time of the
    // tick, the ND beside it (null when it could not be read) and whether the call-outs are still settling after a flight load.
    [Fact]
    public async Task The_captains_screens_are_handed_on_once_a_tick_when_the_pfd_was_read()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var pfd = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        var nd = Lit(A350Screen.CaptainNd, Nd("v2_nd_cpt_arc_20"));
        A350ScreenReading? pfdNow = pfd, ndNow = nd;
        var handed = new List<(A350ScreenReading Pfd, A350ScreenReading? Nd, DateTime At, bool Fresh)>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? pfdNow : s == A350Screen.CaptainNd ? ndNow : null), FlagsMuted, _ => { }, () => now);
        m.SourceDrawn = (p, n, at, fresh) => handed.Add((p, n, at, fresh));
        await m.TickAsync();
        now += TimeSpan.FromMilliseconds(500);
        ndNow = null;
        await m.TickAsync();
        pfdNow = null;
        now += TimeSpan.FromMilliseconds(500);
        await m.TickAsync();   // no PFD: nothing handed on
        Assert.Equal(2, handed.Count);
        Assert.Same(pfd, handed[0].Pfd);
        Assert.Same(nd, handed[0].Nd);
        Assert.Null(handed[1].Nd);
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc), handed[0].At);
        Assert.All(handed, h => Assert.False(h.Fresh));
    }

    // A dark PFD is a reading, and is handed on, so the ND's reader knows it is dark.
    [Fact]
    public async Task A_dark_pfd_is_handed_on_too()
    {
        var dark = DarkReading(A350Screen.CaptainPfd);
        var handed = new List<A350ScreenReading>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? dark : null), _ => false, _ => { });
        m.SourceDrawn = (p, _, _, _) => handed.Add(p);
        await m.TickAsync();
        Assert.Same(dark, Assert.Single(handed));
    }

    // One reader throwing costs that read only: the others still run, and the tick is ended.
    [Fact]
    public async Task A_reader_that_throws_costs_its_read_only()
    {
        var ewd = Lit(A350Screen.EngineWarning, Ewd());
        var pfd = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        int ecam = 0, captain = 0, ended = 0;
        var m = Monitor(Screens(s => s == A350Screen.EngineWarning ? ewd : s == A350Screen.CaptainPfd ? pfd : null), _ => false, _ => { });
        m.EcamDrawn = (_, _) => { ecam++; throw new InvalidOperationException("the E/WD's reader"); };
        m.SourceDrawn = (_, _, _, _) => captain++;
        m.TickEnded = () => ended++;
        await m.TickAsync();
        Assert.Equal((1, 1, 1), (ecam, captain, ended));
    }

    // Review 2026-10-29 (speech 1): after a flight load each FMA column flight B showed differently from flight A was spoken
    // ("FMA vertical clear", "FMA engagement: 1 FD 2, white"). After Rebaseline the new flight's FMA is followed silently
    // for SettleAfterLoad from its first reading.
    [Fact]
    public async Task After_a_flight_load_the_new_flights_fma_is_a_silent_baseline()
    {
        var now = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
        var cpt = new Queue<A350DrawCapture>(new[] { Pfd("v2_pfd_cpt_unaligned"), Pfd("v2_pfd_cpt_unaligned"),
            Pfd("v2_pfd_cpt_ground"), Pfd("v2_pfd_cpt_ground") }.Concat(Enumerable.Repeat(Pfd("v2_pfd_cpt_unaligned"), A350FmaAnnouncer.ClearAfterReads)));
        var fresh = new List<bool>();
        var said = new List<string>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? Lit(s, cpt.Dequeue()) : null), FlagsMuted, said.Add, () => now);
        m.SourceDrawn = (_, _, _, settling) => fresh.Add(settling);
        await m.TickAsync();
        await m.TickAsync();
        m.Rebaseline();
        Assert.Null(m.Latest(A350Screen.CaptainPfd));     // flight A's PFD is not this flight's
        await m.TickAsync();
        await m.TickAsync();                      // flight B's FDs, on as it loads
        Assert.Empty(said);
        Assert.Equal(new[] { false, false, true, true }, fresh);   // settling after the load, said to the ND's reader too
        now += A350EcamMonitor.SettleAfterLoad;
        for (int read = 0; read < A350FmaAnnouncer.ClearAfterReads; read++)
            await m.TickAsync();                  // the FDs going off afterwards is news
        Assert.Contains("FMA engagement clear", said);
    }

    // The ISIS's own STD is read only from its draw, drawn every other tick and kept up to MaxAge, so just after its STD/CHANGE key a
    // draw from before the press said it was still where it had been. A display's draw since a press is one kept at least PressSettle
    // after it; the latest draw stays the latest for everything else. (Review 2026-11-17; the SFD is a gauge, no display unit.)
    [Fact]
    public async Task A_draw_from_before_a_press_is_no_draw_since_it()
    {
        var now = new DateTime(2026, 11, 17, 9, 0, 0, DateTimeKind.Utc);
        var sfd = Sfd();
        var m = New(Screens(_ => null), Each((g, _) => g == "SFD" ? sfd : null), _ => false, _ => { }, () => now);
        await m.TickAsync();
        await m.TickAsync();
        Assert.Same(sfd, m.LatestSincePress("SFD", 0));   // never pressed: the latest
        m.Pressed("SFD", 0);
        Assert.Null(m.LatestSincePress("SFD", 0));
        Assert.Same(sfd, m.Latest("SFD", 0));
        await m.TickAsync();
        await m.TickAsync();
        Assert.Null(m.LatestSincePress("SFD", 0));   // drawn at the press: maybe before it landed
        now += A350PfdMonitor.PressSettle;
        await m.TickAsync();
        await m.TickAsync();
        Assert.Same(sfd, m.LatestSincePress("SFD", 0));
    }

    // The same for a screen: a key that changes it was pressed, so a reading from before it is no reading since it.
    [Fact]
    public async Task A_reading_from_before_a_press_is_no_reading_since_it()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var pfd = Lit(A350Screen.CaptainPfd, A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? pfd : null), _ => false, _ => { }, () => now);
        await m.TickAsync();
        Assert.Same(pfd, m.LatestSincePress(A350Screen.CaptainPfd));   // never pressed: the latest
        m.Pressed(A350Screen.CaptainPfd);
        Assert.Null(m.LatestSincePress(A350Screen.CaptainPfd));
        Assert.Same(pfd, m.Latest(A350Screen.CaptainPfd));
        await m.TickAsync();
        Assert.Null(m.LatestSincePress(A350Screen.CaptainPfd));   // read at the press: maybe before it landed
        now += A350PfdMonitor.PressSettle;
        await m.TickAsync();
        Assert.Same(pfd, m.LatestSincePress(A350Screen.CaptainPfd));
    }

    // A pressed screen of the first officer's is read every tick until a reading since, though nobody has asked for it.
    [Fact]
    public async Task A_pressed_screen_is_read_every_tick_until_a_reading_since()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var asked = new List<A350Screen[]>();
        var m = New(screens =>
        {
            asked.Add(screens);
            return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => Lit(s, Pfd("v2_pfd_fo_ground"))).ToList());
        }, NoGauges, _ => false, _ => { }, () => now);
        for (int t = 0; t < 40; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }   // 20 s: its looks are over
        asked.Clear();
        m.Pressed(A350Screen.FirstOfficerNd);
        for (int t = 0; t < 4; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }
        // At the press (taken before the settle), half a second on (still before it), 1 s on (since): read, and then no more.
        Assert.Equal(new[] { true, true, true, false }, asked.Select(a => a.Contains(A350Screen.FirstOfficerNd)));
        Assert.NotNull(m.LatestSincePress(A350Screen.FirstOfficerNd));
    }

    // Review 2026-11-17 (2): a draw is kept when its tick has drawn everything, though it was taken at the tick's start; a tick
    // that was taken before the press landed and finished well after it still shows the display before the press.
    [Fact]
    public async Task A_draw_taken_before_a_press_is_no_draw_since_it_however_late_it_is_kept()
    {
        var now = new DateTime(2026, 11, 17, 9, 0, 0, DateTimeKind.Utc);
        var sfd = Sfd();
        A350PfdMonitor? m = null;
        bool pressDuringDraw = false;
        m = New(Screens(_ => null), gauges =>
        {
            if (pressDuringDraw && gauges.Any(g => g.Gauge == "SFD"))
            {
                pressDuringDraw = false;
                m!.Pressed("SFD", 0);                                   // the key, while this tick draws
                now += A350PfdMonitor.PressSettle + TimeSpan.FromMilliseconds(200);   // a slow tick
            }
            return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(gauges.Select(g => g.Gauge == "SFD" ? sfd : null).ToList());
        }, _ => false, _ => { }, () => now);
        pressDuringDraw = true;
        await m.TickAsync();
        await m.TickAsync();
        Assert.Same(sfd, m.Latest("SFD", 0));
        Assert.Null(m.LatestSincePress("SFD", 0));
    }

    // Review 2026-11-17 (3): the SFD comes round every other tick, so a draw since a press waited up to two of them (about 3 s when
    // slow) and an entry waiting for it timed out. While a press waits for its draw, the display is drawn every tick.
    [Fact]
    public async Task A_pressed_display_is_drawn_every_tick_until_a_draw_since()
    {
        var now = new DateTime(2026, 11, 17, 9, 0, 0, DateTimeKind.Utc);
        var sfd = Sfd();
        var asked = new List<bool>();
        var m = New(Screens(_ => null), gauges =>
        {
            asked.Add(gauges.Contains(("SFD", 0)));
            return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(gauges.Select(g => g.Gauge == "SFD" ? sfd : null).ToList());
        }, _ => false, _ => { }, () => now);
        for (int i = 0; i < 4; i++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }
        Assert.Equal(new[] { false, true, false, true }, asked);   // RMP and SFD in turn
        asked.Clear();
        m.Pressed("SFD", 0);
        for (int i = 0; i < 5; i++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }
        // At the press (RMP's turn, taken before the settle), half a second on (SFD's turn, still before it), 1 s on (RMP's turn, since):
        // then in turn again (SFD's, RMP's).
        Assert.Equal(new[] { true, true, true, true, false }, asked);
        Assert.NotNull(m.LatestSincePress("SFD", 0));
    }

    // The reader not ready (or no A350 in the sim) answers the whole tick with nothing: nothing is kept or said.
    [Fact]
    public async Task A_tick_the_reader_cannot_read_keeps_nothing()
    {
        var said = new List<string>();
        int ended = 0, gauges = 0;
        var m = New(_ => Task.FromResult<IReadOnlyList<A350ScreenReading>?>(null),
            g => { gauges++; return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(null); }, _ => false, said.Add);
        m.TickEnded = () => ended++;
        await m.TickAsync();
        Assert.Null(m.Latest(A350Screen.CaptainPfd));
        Assert.Null(m.Latest("SFD", 0));
        Assert.Empty(said);
        Assert.Equal((0, 0), (ended, gauges));   // not ready: the gauges are not asked either
    }

    // Review of Task 8 (fix round 1): two reads a tick (about 650 ms each) put the next tick's E/WD read that much later. A tick
    // asks for its screens and its gauges in ONE read, and its speech is flushed when the screens' readers have run.
    [Fact]
    public async Task A_tick_makes_one_read_for_its_screens_and_its_gauges()
    {
        var calls = new List<(A350Screen[] Screens, (string Gauge, int Index)[] Gauges)>();
        bool ended = false;
        var m = new A350PfdMonitor((screens, gauges) =>
        {
            calls.Add((screens, gauges));
            return Task.FromResult<A350TickRead?>(new A350TickRead(screens.Select(Failed).ToList(), gauges.Select(_ => (A350DrawCapture?)null).ToList()));
        }, _ => false, _ => { });
        m.TickEnded = () => ended = true;
        await m.TickAsync();
        await m.TickAsync();
        Assert.True(ended);
        Assert.Equal(2, calls.Count);   // one read a tick
        Assert.Equal(CaptainsSide, calls[0].Screens.Take(5));
        Assert.Contains(("RMP", 0), calls[0].Gauges);
        Assert.Contains(("SFD", 0), calls[1].Gauges);
        Assert.DoesNotContain(calls.SelectMany(c => c.Gauges), g => A350DisplayService.UnitGauges.Contains(g.Gauge));
    }

    // A dark PFD of either kind (no capture at all, or a capture that drew nothing) feeds nothing to the FMA, flag and message
    // readers: the last state is kept, and nothing is called "clear" because a screen went dark.
    [Fact]
    public async Task A_dark_pfd_of_either_kind_feeds_the_fma_nothing()
    {
        var fd = Pfd("v2_pfd_cpt_ground");
        var empty = fd with { Texts = Array.Empty<DrawnText>(), Frames = Array.Empty<DrawnFrame>(), Elements = Array.Empty<DrawnElement>(), Shapes = null };
        A350ScreenReading? now = Lit(A350Screen.CaptainPfd, fd);
        var said = new List<string>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? now : null), FlagsMuted, said.Add);
        await m.TickAsync();
        await m.TickAsync();
        said.Clear();
        var noCapture = DarkReading(A350Screen.CaptainPfd);
        var emptyCapture = Lit(A350Screen.CaptainPfd, empty) with { Dark = true };
        for (int n = 0; n < A350FmaAnnouncer.ClearAfterReads + 2; n++)
        {
            now = n % 2 == 0 ? noCapture : emptyCapture;
            await m.TickAsync();
        }
        now = Lit(A350Screen.CaptainPfd, fd);
        await m.TickAsync();
        Assert.Empty(said);
    }

    // Plan v2-04 Task F1 (the flight to EDDB): with the flaps coming up on the ground the flap indicator's white S and F were left
    // without a position and were said as flags ("S, white", "F, white"). Bare labels the Flaps line covers are no lines: their
    // appearing or going says nothing. The capture after the landing, with its position (FULL), without it, without the letters too.
    [Fact]
    public async Task Dropped_labels_make_no_call_out()
    {
        var landed = A350PfdFlight2Tests.Own("stopped_on_runway");
        var up = A350PfdFlight2Tests.FlapsUp(landed);
        var bare = up with { Texts = up.Texts.Where(t => !(t.X < 330 && t.Y >= 900 && t.Text.Trim() is "S" or "F")).ToList() };
        var reads = new Queue<A350DrawCapture>(new[] { landed, landed, up, up, up, up, bare, bare, up, up, up, up, landed, landed });
        var said = new List<string>();
        var m = Monitor(Screens(s => s == A350Screen.CaptainPfd ? Lit(s, reads.Dequeue()) : null), _ => false, said.Add);
        while (reads.Count > 0) await m.TickAsync();
        Assert.Empty(said);
    }
    /// <summary>The gauges each of <paramref name="ticks"/> ticks half a second apart asks for, every draw good and blank;
    /// <paramref name="between"/> runs before each tick (a status display reading a display).</summary>
    private static async Task<(A350PfdMonitor Monitor, List<(string Gauge, int Index)[]> Asked)> Schedule(int ticks, Action<A350PfdMonitor, int>? between = null)
    {
        var now = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
        var asked = new List<(string Gauge, int Index)[]>();
        var m = New(Screens(_ => null), gauges =>
        {
            asked.Add(gauges);
            return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(gauges.Select(g => (A350DrawCapture?)new A350DrawCapture(g.Gauge,
                Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)).ToList());
        }, _ => false, _ => { }, () => now);
        for (int t = 0; t < ticks; t++)
        {
            between?.Invoke(m, t);
            await m.TickAsync();
            now += TimeSpan.FromMilliseconds(500);
        }
        return (m, asked);
    }

    // Perf review 2026-10-30 and the owner's question: RMP 1 and the SFD are drawn in turn (X and Alt+I read them at once); a
    // display only a status display or window reads is drawn now and then while none reads it, often enough that its latest draw is
    // never too old to show. The units' gauges (EFIS, CTR, MFD) are never asked for: their screens are read.
    [Fact]
    public async Task The_background_gauges_are_drawn_in_turn_and_the_quiet_ones_kept_but_seldom()
    {
        var (m, asked) = await Schedule(40);   // 20 s
        int Count((string, int) g) => asked.Count(t => t.Contains(g));
        Assert.True(Count(("RMP", 0)) >= 15 && Count(("SFD", 0)) >= 15, $"RMP 1 {Count(("RMP", 0))}, SFD {Count(("SFD", 0))}");
        foreach (var q in A350PfdMonitor.Quiet)
        {
            Assert.InRange(Count(q), 1, 2);
            Assert.NotNull(m.Latest(q.Gauge, q.Index));
        }
        Assert.DoesNotContain(asked.SelectMany(a => a), g => A350DisplayService.UnitGauges.Contains(g.Gauge));
    }

    [Fact]
    public async Task A_quiet_display_read_is_drawn_every_tick_while_it_is_read()
    {
        var (_, asked) = await Schedule(40, (m, t) => { if (t >= 10 && t < 20) m.Latest("FCU", 0); });
        Assert.Equal(20, Enumerable.Range(10, 20).Count(t => asked[t].Contains(("FCU", 0))));
    }

    // Final review 2026-10-30: a quiet display was marked drawn when a tick asked for it while the reader could not draw
    // (preparing, or no A350 while a flight loads), so once it could, the quiet displays waited 15 s for a first draw.
    [Fact]
    public async Task The_quiet_displays_are_drawn_as_soon_as_the_reader_can_draw()
    {
        var now = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
        bool ready = false;
        var asked = new List<(string Gauge, int Index)[]>();
        var askedScreens = new List<A350Screen[]>();
        var m = New(screens =>
        {
            if (!ready) return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(null);
            askedScreens.Add(screens);
            return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => Lit(s, Pfd("v2_pfd_fo_ground"))).ToList());
        }, gauges =>
        {
            if (!ready) return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(null);
            asked.Add(gauges);
            return Task.FromResult<IReadOnlyList<A350DrawCapture?>?>(gauges.Select(g => (A350DrawCapture?)new A350DrawCapture(g.Gauge,
                Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)).ToList());
        }, _ => false, _ => { }, () => now);
        for (int t = 0; t < 8; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }
        ready = true;
        for (int t = 0; t < A350PfdMonitor.Quiet.Count + A350PfdMonitor.QuietScreens.Count; t++) { await m.TickAsync(); now += TimeSpan.FromMilliseconds(500); }
        foreach (var q in A350PfdMonitor.Quiet) Assert.Contains(asked, g => g.Contains(q));
        foreach (var q in A350PfdMonitor.QuietScreens) Assert.Contains(askedScreens, s => s.Contains(q));
    }

    // ---- plan v2-06 Task 1: the call-outs follow the captain's displays, else the first officer's ----

    private sealed class Sides
    {
        public bool CaptainShown = true, FirstOfficerShown = true, CaptainFails, FirstOfficerFails;
        public string CaptainFixture = "v2_pfd_cpt_ground", FirstOfficerFixture = "v2_pfd_fo_ground";
    }

    private static (A350PfdMonitor Monitor, List<string> Said, List<A350Screen[]> Asked, List<(A350ScreenReading Pfd, A350ScreenReading? Nd)> Handed)
        SourceMonitor(Sides sides, Func<string, bool>? muted = null)
    {
        var cap = Pfd(sides.CaptainFixture);
        var fo = Pfd(sides.FirstOfficerFixture);
        var said = new List<string>();
        var asked = new List<A350Screen[]>();
        var handed = new List<(A350ScreenReading Pfd, A350ScreenReading? Nd)>();
        A350ScreenReading? One(A350Screen s) => s switch
        {
            A350Screen.CaptainPfd or A350Screen.CaptainNd => sides.CaptainFails ? null : sides.CaptainShown ? Lit(s, cap) : DarkReading(s),
            A350Screen.FirstOfficerPfd or A350Screen.FirstOfficerNd => sides.FirstOfficerFails ? null : sides.FirstOfficerShown ? Lit(s, fo) : DarkReading(s),
            _ => null,
        };
        var read = Screens(One);
        var m = New(screens => { asked.Add(screens); return read(screens); }, NoGauges, muted ?? FlagsMuted, said.Add);
        m.SourceDrawn = (p, n, _, _) => handed.Add((p, n));
        return (m, said, asked, handed);
    }

    private static List<string> SourceLines(List<string> said) =>
        said.Where(l => l.StartsWith("Call-outs from", StringComparison.Ordinal)).ToList();

    /// <summary>Ticks until the monitor's source is <paramref name="source"/> (a few ticks at most: the first officer's screens are
    /// read the tick after the captain's PFD was found not shown).</summary>
    private static async Task TickUntil(A350PfdMonitor m, A350Screen? source)
    {
        for (int n = 0; n < 6 && m.Source != source; n++) await m.TickAsync();
        Assert.Equal(source, m.Source);
    }

    [Fact]
    public async Task The_captains_pfd_is_the_source_while_shown()
    {
        var sides = new Sides();
        var (m, said, _, handed) = SourceMonitor(sides);
        for (int n = 0; n < 4; n++) await m.TickAsync();
        Assert.Equal(A350Screen.CaptainPfd, m.Source);
        Assert.Equal(4, handed.Count);
        Assert.All(handed, h => Assert.Equal(A350Screen.CaptainPfd, h.Pfd.Screen));
        Assert.Empty(SourceLines(said));
    }

    [Fact]
    public async Task The_first_officers_takes_over_and_it_is_said_once()
    {
        var sides = new Sides();
        var (m, said, _, handed) = SourceMonitor(sides);
        await m.TickAsync();
        sides.CaptainShown = false;
        await TickUntil(m, A350Screen.FirstOfficerPfd);   // the source changes once two reads agree
        Assert.Equal(new[] { "Call-outs from the first officer's PFD." }, SourceLines(said));
        Assert.Equal(A350Screen.FirstOfficerPfd, handed[^1].Pfd.Screen);
        for (int n = 0; n < 5; n++) await m.TickAsync();
        Assert.Single(SourceLines(said));
    }

    [Fact]
    public async Task The_captains_returning_is_said_once()
    {
        var sides = new Sides { CaptainShown = false };
        var (m, said, _, _) = SourceMonitor(sides);
        await TickUntil(m, A350Screen.FirstOfficerPfd);
        for (int n = 0; n < 3; n++) await m.TickAsync();
        Assert.Empty(SourceLines(said));   // the first read is the baseline: the first officer's, said nothing
        sides.CaptainShown = true;
        await TickUntil(m, A350Screen.CaptainPfd);
        Assert.Equal(new[] { "Call-outs from the captain's PFD." }, SourceLines(said));
        for (int n = 0; n < 4; n++) await m.TickAsync();
        Assert.Single(SourceLines(said));
    }

    [Fact]
    public async Task Neither_shown_is_silent()
    {
        var sides = new Sides { CaptainShown = false, FirstOfficerShown = false };
        var (m, said, _, handed) = SourceMonitor(sides);
        for (int n = 0; n < 6; n++) await m.TickAsync();
        Assert.Null(m.Source);
        Assert.Empty(SourceLines(said));
        // No source: the dark captain's PFD is handed on as before, so the ND's reader knows its screen went dark.
        Assert.NotEmpty(handed);
        Assert.All(handed, h => Assert.Equal((A350Screen.CaptainPfd, true), (h.Pfd.Screen, h.Pfd.Dark)));
        sides.FirstOfficerShown = true;
        for (int n = 0; n < 6; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, m.Source);
        Assert.Empty(SourceLines(said));   // from none: nothing said
    }

    [Fact]
    public async Task The_first_read_says_nothing()
    {
        var sides = new Sides { CaptainShown = false };
        var (m, said, _, _) = SourceMonitor(sides);
        for (int n = 0; n < 8; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, m.Source);
        Assert.Empty(SourceLines(said));
    }

    [Fact]
    public async Task A_muted_row_says_nothing()
    {
        var sides = new Sides();
        var (m, said, _, handed) = SourceMonitor(sides, key => key == A350MonitorSource.RowKey || FlagsMuted(key));
        await m.TickAsync();
        sides.CaptainShown = false;
        for (int n = 0; n < 8; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, m.Source);   // the source still moves
        Assert.Empty(SourceLines(said));
        Assert.Equal(A350Screen.FirstOfficerPfd, handed[^1].Pfd.Screen);
    }

    [Fact]
    public async Task The_nd_messages_follow_the_same_source()
    {
        var sides = new Sides();
        var (m, _, _, handed) = SourceMonitor(sides);
        await m.TickAsync();
        Assert.Equal(A350Screen.CaptainNd, handed[^1].Nd!.Screen);
        sides.CaptainShown = false;
        for (int n = 0; n < 5; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, handed[^1].Pfd.Screen);
        Assert.Equal(A350Screen.FirstOfficerNd, handed[^1].Nd!.Screen);
    }

    // A reading that could not be made is no evidence: the captain's failing for many ticks while the first officer's reads fine
    // changes nothing, in what is said or in the side the Output read-outs read.
    [Fact]
    public async Task A_captains_reading_that_fails_says_nothing()
    {
        var sides = new Sides();
        var (m, said, _, handed) = SourceMonitor(sides);
        for (int n = 0; n < 3; n++) await m.TickAsync();
        sides.CaptainFails = true;
        int before = handed.Count;
        for (int n = 0; n < 8; n++) await m.TickAsync();
        Assert.Empty(SourceLines(said));
        Assert.Equal(A350Screen.CaptainPfd, m.Source);
        Assert.Equal(before, handed.Count);
        sides.CaptainFails = false;
        for (int n = 0; n < 4; n++) await m.TickAsync();
        Assert.Empty(SourceLines(said));
        Assert.Equal(A350Screen.CaptainPfd, m.Source);
    }

    [Fact]
    public async Task A_first_officers_reading_that_fails_does_not_drop_the_source()
    {
        var sides = new Sides { CaptainShown = false };
        var (m, said, _, _) = SourceMonitor(sides);
        await TickUntil(m, A350Screen.FirstOfficerPfd);
        sides.FirstOfficerFails = true;
        for (int n = 0; n < 8; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, m.Source);
        Assert.Empty(SourceLines(said));
        sides.FirstOfficerFails = false;
        for (int n = 0; n < 4; n++) await m.TickAsync();
        Assert.Equal(A350Screen.FirstOfficerPfd, m.Source);
        Assert.Empty(SourceLines(said));
    }

    // The call-outs are observed from the settled source only: while a change is pending nothing is read from the new side, and on
    // the tick it settles the sentence comes before any call-out from it.
    [Fact]
    public async Task The_source_sentence_comes_before_the_new_sides_first_callout()
    {
        var sides = new Sides { CaptainFixture = "v2_pfd_cpt_unaligned", FirstOfficerFixture = "v2_pfd_fo_ground" };
        var (m, said, _, _) = SourceMonitor(sides, _ => false);
        for (int n = 0; n < 4; n++) await m.TickAsync();   // the captain's FMA is the baseline
        said.Clear();
        sides.CaptainShown = false;
        for (int n = 0; n < 10; n++) await m.TickAsync();
        int sentence = said.FindIndex(l => l.StartsWith("Call-outs from", StringComparison.Ordinal));
        int fma = said.FindIndex(l => l.StartsWith("FMA", StringComparison.Ordinal));
        Assert.True(sentence >= 0 && fma >= 0, string.Join(" | ", said));
        Assert.True(sentence < fma, string.Join(" | ", said));
    }

    [Fact]
    public async Task A_muted_source_row_still_moves_the_callouts_to_the_new_side()
    {
        var sides = new Sides { CaptainFixture = "v2_pfd_cpt_unaligned", FirstOfficerFixture = "v2_pfd_fo_ground" };
        var (m, said, _, _) = SourceMonitor(sides, key => key == A350MonitorSource.RowKey);
        for (int n = 0; n < 4; n++) await m.TickAsync();
        said.Clear();
        sides.CaptainShown = false;
        for (int n = 0; n < 10; n++) await m.TickAsync();
        Assert.Empty(SourceLines(said));
        Assert.Contains(said, l => l.StartsWith("FMA", StringComparison.Ordinal));
    }

    // A source that flips (a unit restarting, a display cycling) is said once it settles, never on every tick.
    [Fact]
    public async Task A_flapping_captains_pfd_is_said_once_it_settles_through_the_monitor()
    {
        var sides = new Sides();
        var (m, said, _, _) = SourceMonitor(sides);
        await m.TickAsync();
        // Pairs of ticks, so the first officer's is picked (one read) and dropped again, never two reads in a row.
        for (int flip = 0; flip < 12; flip++)
        {
            sides.CaptainShown = flip / 2 % 2 == 0;
            await m.TickAsync();
        }
        Assert.Empty(SourceLines(said));
        Assert.Equal(A350Screen.CaptainPfd, m.Source);
        sides.CaptainShown = false;
        for (int n = 0; n < 6; n++) await m.TickAsync();
        Assert.Equal(new[] { "Call-outs from the first officer's PFD." }, SourceLines(said));
    }

    // The first officer's PFD and ND are read in the tick's one read, never in a read of their own: the tick after the captain's PFD
    // was found shown nowhere asks for them with the captain's side.
    [Fact]
    public async Task The_first_officers_screens_are_read_in_the_ticks_one_read()
    {
        var sides = new Sides();
        var (m, _, asked, _) = SourceMonitor(sides);
        await m.TickAsync();
        sides.CaptainShown = false;
        await m.TickAsync();   // finds it not shown
        await m.TickAsync();
        Assert.Equal(3, asked.Count);   // one read a tick
        Assert.Equal(CaptainsSide, asked[2].Take(5));
        Assert.Contains(A350Screen.FirstOfficerPfd, asked[2]);
        Assert.Contains(A350Screen.FirstOfficerNd, asked[2]);
        Assert.Equal(asked[2].Length, asked[2].Distinct().Count());
    }
}
