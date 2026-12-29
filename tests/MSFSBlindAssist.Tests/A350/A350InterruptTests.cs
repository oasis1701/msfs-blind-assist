using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// Plan 28 Task 11 (D11, D16): a new E/WD line with red in it and a red PFD flag interrupt; amber and everything else stay queued.
// Every red line goes to speakNow, the rest to speak; what a tick says is spoken at its end, its red lines first, the first of them
// interrupting (R6: an interrupt cancels the screen reader's pending speech; M5: the tick's other red lines right behind it); one
// gate for the service lets one interrupt through in four seconds. TCAS interrupts for a resolution advisory only: "Traffic" and "Clear of conflict" are queued.
public class A350InterruptTests
{
    private static readonly A350DrawCapture Dark =
        new("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);

    /// <summary>Everything said, in order: whether it went to speakNow, and the line.</summary>
    private sealed class Log : List<(bool Now, string Line)>
    {
        public void Queued(string line) => Add((false, line));
        public void Interrupt(string line) => Add((true, line));
    }

    /// <summary>A capture with every text of one color drawn in another.</summary>
    private static A350DrawCapture Recolor(A350DrawCapture cap, string from, string to, Func<DrawnText, bool>? only = null) =>
        cap with { Texts = cap.Texts.Select(t => t.ColourName == from && (only?.Invoke(t) ?? true) ? t with { Colour = A350Rgba.Of(to) } : t).ToList() };

    /// <summary>A 2.0.0 center upper unit capture as the bridge hands it to the E/WD monitor, the system display's texts (its warning
    /// display) recolored where <paramref name="recolor"/> says.</summary>
    private static A350DrawCapture Unit(string v2, Func<A350DrawCapture, A350DrawCapture>? recolor = null)
    {
        var engineWarning = A350Fixtures.OwnOf(v2 + ".json", A350Ewd.EngineWarningClass)!;
        var systemDisplay = A350Fixtures.OwnOf(v2 + ".json", A350Ewd.SystemDisplayClass)!;
        return A350Ewd.Pair(new A350ScreenReading?[]
        {
            A350PfdMonitorTests.Lit(A350Screen.EngineWarning, engineWarning),
            A350PfdMonitorTests.Lit(A350Screen.SystemDisplay, recolor?.Invoke(systemDisplay) ?? systemDisplay),
        })!;
    }

    /// <summary>The E/WD before take-off with the speed brakes out, its amber cautions drawn red too: four lines, three of them red
    /// ("CONFIG SPEED BRAKES NOT RETRACTED" first, its cyan CLEAR after it).</summary>
    private static A350DrawCapture RedConfig() => Unit("v2_ewd_alerts_3", sd => Recolor(sd, "amber", "red"));

    private const string Config = "CONFIG SPEED BRAKES NOT RETRACTED";

    /// <summary>The E/WD with GEN 1A failed and its procedure: five lines, the amber title first, none red.</summary>
    private static A350DrawCapture Gen1a() => Unit("v2_ewd_gen1a_procedure");

    private const string Gen1aFault = "ELEC GEN 1A FAULT, amber";

    /// <summary>A PFD's own capture of these texts, as A350PfdFlagTests draws one.</summary>
    private static A350DrawCapture Pfd(params (string Text, float X, float Y, string Colour)[] texts) =>
        new("DU_A350", texts.Select(t => new DrawnText(t.Text, t.X, t.Y, t.X, t.Y, 0, A350Rgba.Of(t.Colour))).ToList(),
            Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);

    private static readonly DrawnText PullUpText = new("PULL UP", 359, 400, 359, 400, 0, A350Rgba.Of("red"));

    private static A350DrawCapture WithPullUp(A350DrawCapture cap) => cap with { Texts = cap.Texts.Append(PullUpText).ToList() };

    private static A350PfdMonitor PfdMonitor(Func<A350DrawCapture?> captain, Func<string, bool> muted, Log log) =>
        A350PfdMonitorTests.Showing(s => s == A350Screen.CaptainPfd ? captain() : null, muted, log.Queued, null, log.Interrupt);

    /// <summary>A screen of the center upper unit in a paired unit draw: its own display's capture, dark where the draw holds none
    /// (<see cref="Dark"/>), and one that could not be read with no draw.</summary>
    private static A350ScreenReading Part(A350DrawCapture? unit, A350Screen screen)
    {
        if (unit is not { Ok: true }) return A350PfdMonitorTests.Failed(screen);
        string cls = screen == A350Screen.EngineWarning ? A350Ewd.EngineWarningClass : A350Ewd.SystemDisplayClass;
        var own = unit.Displays is { Count: > 0 } ? A350UnitSplit.Split(unit).Where(p => p.Display.Class == cls).Select(p => p.Own).FirstOrDefault() : null;
        return own is null ? A350PfdMonitorTests.DarkReading(screen) : A350PfdMonitorTests.Lit(screen, own);
    }

    /// <summary>A display tick as MainForm wires it: the center upper unit's two screens paired to the E/WD monitor, both monitors into
    /// one tick's speech, flushed at the tick's end into <paramref name="log"/>. <paramref name="unit"/> and <paramref name="captain"/>
    /// are asked once a tick.</summary>
    private static A350PfdMonitor Batched(Func<A350DrawCapture?> unit, Func<A350DrawCapture?> captain, Func<string, bool> muted, Log log)
    {
        var tick = new A350TickSpeech(log.Queued, log.Interrupt);
        var ecam = new A350EcamMonitor(muted, tick.Say, null, tick.SayNow);
        var m = A350PfdMonitorTests.New(screens =>
            {
                var drawn = unit();
                var pfd = captain();
                return Task.FromResult<IReadOnlyList<A350ScreenReading>?>(screens.Select(s => s switch
                {
                    A350Screen.EngineWarning or A350Screen.SystemDisplay => Part(drawn, s),
                    A350Screen.CaptainPfd when pfd is { Ok: true } => A350PfdMonitorTests.Lit(s, pfd),
                    _ => A350PfdMonitorTests.Failed(s),
                }).ToList());
            },
            A350PfdMonitorTests.NoGauges, muted, tick.Say, null, tick.SayNow);
        m.EcamDrawn = (ewd, sd) => ecam.Observe(A350Ewd.Pair(new[] { ewd, sd }));
        m.TickEnded = tick.Flush;
        return m;
    }

    /// <summary>The flag rows of every flag the unaligned PFD draws (ATT and the rest), muted so a test hears only its own and PULL UP:
    /// with the old shared row split (<see cref="A350PfdFlagAnnouncer.SplitDone"/>), the shared row mutes only the flags it keeps.</summary>
    private static Func<string, bool> UnalignedFlagsMuted()
    {
        string pullUp = A350PfdFlagAnnouncer.MuteKeyFor("PULL UP, red");
        Assert.NotEqual(A350PfdFlagAnnouncer.MuteKey, pullUp);
        var keys = A350Pfd.ReadParts(A350PfdMonitorTests.Pfd("v2_pfd_cpt_unaligned")).Rest.Select(A350PfdFlagAnnouncer.MuteKeyFor)
            .Append(A350PfdFlagAnnouncer.SplitDone).ToHashSet();
        keys.Remove(pullUp);
        return keys.Contains;
    }

    private static async Task Ticks(A350PfdMonitor m, int count)
    {
        for (int n = 0; n < count; n++) await m.TickAsync();
    }

    [Fact]
    // Final review M5: the monitor hands every red line to speakNow; which one interrupts is A350TickSpeech's (the tick's first)
    // and the gate's.
    public void Every_red_line_goes_to_speak_now_and_the_rest_queue()
    {
        var log = new Log();
        var m = new A350EcamMonitor(_ => false, log.Queued, null, log.Interrupt);
        var red = RedConfig();
        foreach (var cap in new[] { Dark, Dark, red, red }) m.Observe(cap);
        Assert.Equal(4, log.Count);
        Assert.Equal((true, Config + ", red"), log[0]);
        Assert.All(log, l => Assert.Equal(A350InterruptGate.HoldsRed(l.Line), l.Now));
        Assert.True(log.Count(l => l.Now) > 1);

        // The next read's red line goes there in its turn: the gate across reads is MainForm's (A350InterruptGate).
        log.Clear();
        var bat = Unit("v2_unit_center_upper_ground", sd => Recolor(sd, "amber", "red"));   // a battery's emergency switch off, drawn red
        m.Observe(bat);
        m.Observe(bat);
        Assert.Contains((true, "ELEC BAT EMER 1 OFF, red"), log);
    }

    [Fact]
    public void Amber_is_queued()
    {
        var log = new Log();
        var m = new A350EcamMonitor(_ => false, log.Queued, null, log.Interrupt);
        var gen1a = Gen1a();
        foreach (var cap in new[] { Dark, Dark, gen1a, gen1a }) m.Observe(cap);
        Assert.Equal(5, log.Count);
        Assert.All(log, l => Assert.False(l.Now));
        Assert.Equal(Gen1aFault, log[0].Line);
    }

    [Fact]
    public async Task A_muted_row_says_nothing_either_way()
    {
        var log = new Log();
        var ecam = new A350EcamMonitor(key => A350EcamMonitor.Rows.Any(r => r.Key == key), log.Queued, null, log.Interrupt);
        var red = RedConfig();
        foreach (var cap in new[] { Dark, Dark, red, red }) ecam.Observe(cap);
        var pullUp = Pfd(("PULL UP", 359, 400, "red"));
        var pfd = PfdMonitor(() => pullUp, key => key == A350PfdFlagAnnouncer.MuteKeyFor("PULL UP, red"), log);
        await Ticks(pfd, 3);
        Assert.Empty(log);

        // Nor while the call-outs settle after a flight load.
        var at = new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc);
        var settling = new A350EcamMonitor(_ => false, log.Queued, () => at, log.Interrupt);
        settling.Rebaseline();
        foreach (var cap in new[] { Dark, Dark, red, red }) settling.Observe(cap);
        Assert.Empty(log);
    }

    [Fact]
    public async Task A_red_pfd_flag_interrupts()
    {
        var log = new Log();
        await Ticks(PfdMonitor(() => Pfd(("PULL UP", 359, 400, "red")), _ => false, log), 3);
        Assert.Equal(new[] { (true, "PULL UP, red") }, log);
    }

    [Fact]
    public async Task An_amber_pfd_flag_is_queued()
    {
        var log = new Log();
        await Ticks(PfdMonitor(() => Pfd(("T", 700, 480, "amber"), ("C", 700, 508, "amber"), ("A", 700, 535, "amber"), ("S", 700, 563, "amber")),
            _ => false, log), 3);
        Assert.Equal(new[] { (false, "TCAS, amber") }, log);
    }

    // A350PfdFlagAnnouncer takes a flag in Needed of the last Window reads and calls it new again only after GoneAfter reads without
    // it: a red flag blinking off and on inside that window reaches speakNow once, and is never queued besides.
    [Fact]
    public async Task A_flag_that_flashes_interrupts_once()
    {
        var log = new Log();
        int read = 0;
        var pullUp = Pfd(("PULL UP", 359, 400, "red"));
        var off = Pfd();
        await Ticks(PfdMonitor(() => read++ % 2 == 0 ? pullUp : off, _ => false, log), 12);
        Assert.Equal(new[] { (true, "PULL UP, red, flashing") }, log);
    }

    [Fact]
    public async Task Without_a_speak_now_everything_is_queued()
    {
        var said = new List<string>();
        var ecam = new A350EcamMonitor(_ => false, said.Add);
        var red = RedConfig();
        foreach (var cap in new[] { Dark, Dark, red, red }) ecam.Observe(cap);
        Assert.Equal(4, said.Count);
        Assert.Equal(Config + ", red", said[0]);

        said.Clear();
        var pfd = A350PfdMonitorTests.Showing(s => s == A350Screen.CaptainPfd ? Pfd(("PULL UP", 359, 400, "red")) : null, _ => false, said.Add);
        await Ticks(pfd, 3);
        Assert.Equal(new[] { "PULL UP, red" }, said);
    }

    // Review round 1 (a): an E/WD read whose amber line comes ahead of its red one. Spoken in read order, the amber line reached the
    // screen reader first and the interrupt cancelled it; spoken at the tick's end, the red line goes first and the amber one after.
    [Fact]
    public async Task A_red_line_is_spoken_before_the_queued_lines_of_its_tick()
    {
        var log = new Log();
        // GEN 1A's procedure with its third line (white) redrawn red: two lines come ahead of it.
        var thirdLine = Unit("v2_ewd_gen1a_procedure", sd => Recolor(sd, "white", "red", t => t.Text.Contains("RESET NOT SUCCESSFUL", StringComparison.Ordinal)));
        int unitRead = 0;
        await Ticks(Batched(() => unitRead++ < 2 ? Dark : thirdLine, () => null, _ => false, log), 4);
        Assert.True(log.Count > 1);
        Assert.True(log[0].Now);
        Assert.Contains(", red", log[0].Line);
        Assert.All(log.Skip(1), l => Assert.False(l.Now));
        Assert.Equal(Gen1aFault, log[1].Line);   // the read's first line, queued after the interrupt
    }

    // Review round 1 (b): the FMA changes are read before the flags; an FMA change and a red flag in one tick lost the FMA line.
    [Fact]
    public async Task An_fma_change_and_a_red_flag_in_one_tick_lose_no_line()
    {
        var log = new Log();
        var unaligned = A350PfdMonitorTests.Pfd("v2_pfd_cpt_unaligned");
        var ground = WithPullUp(A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground"));
        var reads = new Queue<A350DrawCapture>(new[] { unaligned, unaligned, ground, ground });
        // The unaligned PFD raises flags (ATT and more): their own rows are muted, so the tick holds the FMA change and PULL UP only.
        await Ticks(Batched(() => null, () => reads.Dequeue(), UnalignedFlagsMuted(), log), 4);
        Assert.Equal(new[] { (true, "PULL UP, red"), (false, "FMA engagement: 1 FD 2, white") }, log);
    }

    // Review round 1 (c): the E/WD is read first in a tick; its amber lines were posted, then a red PFD flag let through the gate
    // cancelled them.
    [Fact]
    public async Task An_amber_ewd_line_and_a_red_pfd_flag_in_one_tick_lose_no_line()
    {
        var log = new Log();
        int unitRead = 0, pfdRead = 0;
        var gen1a = Gen1a();
        var pullUp = Pfd(("PULL UP", 359, 400, "red"));
        await Ticks(Batched(() => unitRead++ < 2 ? Dark : gen1a, () => pfdRead++ < 2 ? Pfd() : pullUp, _ => false, log), 4);
        Assert.Equal(6, log.Count);
        Assert.Equal((true, "PULL UP, red"), log[0]);
        Assert.All(log.Skip(1), l => Assert.False(l.Now));
        Assert.Equal(Gen1aFault, log[1].Line);
    }

    [Fact]
    public async Task A_second_red_line_in_the_tick_is_queued()
    {
        var log = new Log();
        int unitRead = 0, pfdRead = 0;
        var red = RedConfig();
        var pullUp = Pfd(("PULL UP", 359, 400, "red"));
        await Ticks(Batched(() => unitRead++ < 2 ? Dark : red, () => pfdRead++ < 2 ? Pfd() : pullUp, _ => false, log), 4);
        Assert.Equal(5, log.Count);
        Assert.Equal((true, Config + ", red"), log[0]);   // the E/WD is read first in a tick
        Assert.Single(log, l => l.Now);
        Assert.Contains((false, "PULL UP, red"), log);
        // Final review M5: every red line of the tick comes before the rest, so the flag waits behind the E/WD's red lines only,
        // never behind its cyan procedure lines.
        int lastRed = log.FindLastIndex(l => A350InterruptGate.HoldsRed(l.Line));
        int firstOther = log.FindIndex(l => !A350InterruptGate.HoldsRed(l.Line));
        Assert.True(firstOther < 0 || lastRed < firstOther, string.Join(" | ", log.Select(l => l.Line)));
    }

    // Final review M9: a tick whose draw comes back after an aircraft switch disposed the monitor speaks nothing it collected.
    [Fact]
    public async Task A_tick_that_ends_after_a_dispose_says_nothing()
    {
        var drawn = new TaskCompletionSource<IReadOnlyList<A350ScreenReading>?>();
        A350Screen[] asked = Array.Empty<A350Screen>();
        bool ended = false;
        var m = A350PfdMonitorTests.New(s => { asked = s; return drawn.Task; }, A350PfdMonitorTests.NoGauges, _ => false, _ => { });
        m.TickEnded = () => ended = true;
        var running = m.TickAsync();
        m.Dispose();
        drawn.SetResult(asked.Select(A350PfdMonitorTests.Failed).ToList());
        await running;
        Assert.False(ended);

        // Not disposed, the same tick ends.
        var live = new TaskCompletionSource<IReadOnlyList<A350ScreenReading>?>();
        var n = A350PfdMonitorTests.New(s => { asked = s; return live.Task; }, A350PfdMonitorTests.NoGauges, _ => false, _ => { });
        n.TickEnded = () => ended = true;
        var tick = n.TickAsync();
        live.SetResult(asked.Select(A350PfdMonitorTests.Failed).ToList());
        await tick;
        Assert.True(ended);
        n.Dispose();
    }

    [Fact]
    public async Task A_tick_with_no_red_speaks_in_order_and_queued()
    {
        var log = new Log();
        int unitRead = 0;
        var gen1a = Gen1a();
        await Ticks(Batched(() => unitRead++ < 2 ? Dark : gen1a, () => null, _ => false, log), 4);

        var direct = new List<string>();
        var m = new A350EcamMonitor(_ => false, direct.Add);
        foreach (var cap in new[] { Dark, Dark, gen1a, gen1a }) m.Observe(cap);
        Assert.Equal(direct.Select(l => (false, l)), log);
        Assert.Equal(5, log.Count);
    }

    // An FMA change is no flag: queued whatever its color.
    [Fact]
    public async Task A_red_fma_change_stays_queued()
    {
        var log = new Log();
        var unaligned = A350PfdMonitorTests.Pfd("v2_pfd_cpt_unaligned");
        var redFds = Recolor(A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground"), "white", "red");
        var reads = new Queue<A350DrawCapture>(new[] { unaligned, unaligned, redFds, redFds, redFds });
        // Every flag row muted: what the redrawn PFD raises as flags is not this test's.
        await Ticks(PfdMonitor(() => reads.Dequeue(),
            key => key == A350PfdFlagAnnouncer.MuteKey || key.StartsWith("A350_PFD_MSG_", StringComparison.Ordinal), log), 5);
        Assert.Contains(log, l => l.Line.StartsWith("FMA ", StringComparison.Ordinal) && l.Line.Contains(", red", StringComparison.Ordinal));
        Assert.All(log, l => Assert.False(l.Now));
    }

    [Fact]
    public void The_gate_lets_one_interrupt_through_in_four_seconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), A350InterruptGate.Quiet);
        var gate = new A350InterruptGate();
        var t0 = new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(gate.TryInterrupt(t0));
        Assert.False(gate.TryInterrupt(t0.AddSeconds(1)));
        Assert.False(gate.TryInterrupt(t0.AddSeconds(3.9)));   // a refused one keeps no time: four seconds from the one let through
        Assert.True(gate.TryInterrupt(t0.AddSeconds(4)));
        Assert.False(gate.TryInterrupt(t0.AddSeconds(7.9)));
        Assert.True(gate.TryInterrupt(t0.AddSeconds(8)));

        // From any thread: of many at once, one is let through.
        var many = new A350InterruptGate();
        int through = 0;
        Parallel.For(0, 64, _ => { if (many.TryInterrupt(t0)) Interlocked.Increment(ref through); });
        Assert.Equal(1, through);
    }

    private static string Key(string lvar) => A350TcasCallouts.Advisories.Single(a => a.Var == lvar).Key;

    /// <summary>Each advisory key raised once in a flight past the seed's settle, as ObserveTcas says it.</summary>
    private static SpeechCapture Definition(double target, params string[] keys) => Definition(target, null, keys);

    private static SpeechCapture Definition(double target, A350InterruptGate? gate, params string[] keys)
    {
        long now = 100_000;
        var cache = new Dictionary<string, double> { [A350TcasCallouts.TargetKey] = target };
        var speech = new SpeechCapture();
        var def = new IniBuildsA350Definition
        {
            InterruptGate = gate,
            Clock = () => now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = _ => false,
            ActiveBatches = _ => new[] { 0 },
        };
        def.Attach(new SimConnectManager(IntPtr.Zero));
        _ = def.GetVariables();
        def.OnContinuousBatchDelivered(0);
        now += MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs;
        def.OnContinuousBatchDelivered(0);
        foreach (var key in keys)
        {
            def.ProcessSimVarUpdate(key, 1, speech);
            now += 1000;
            def.OnContinuousBatchDelivered(0);
        }
        return speech;
    }

    [Fact]
    public void A_resolution_advisory_interrupts_and_traffic_is_queued()
    {
        var tcas = new A350TcasCallouts();
        tcas.Deliver(Key("INI_TCAS_TRAFFIC"), 1, 0);
        Assert.Equal(("TCAS: Traffic.", false), tcas.Flush(1000, 0));
        tcas.Deliver(Key("INI_TCAS_CLIMB"), 1, 2000);
        Assert.Equal(("TCAS: Climb. Fly vertical speed plus 1500 feet per minute.", true), tcas.Flush(3000, 1500));
        tcas.Deliver(Key("INI_TCAS_CLIMB"), 0, 4000);
        tcas.Deliver(Key("INI_TCAS_TRAFFIC"), 0, 4000);
        tcas.Deliver(Key("INI_TCAS_TRAFFIC"), 1, 5000);
        tcas.Deliver(Key("INI_TCAS_DESCENT"), 1, 5050);
        Assert.Equal(("TCAS: Traffic. Descend.", true), tcas.Flush(6000, 0));   // one advisory in the sentence commands a rate

        // Said under a comma-decimal culture: the words do not change, only how they are spoken.
        var speech = TestCulture.Run("de-DE", () => Definition(1500, "A350_TCAS_TRAFFIC", "A350_TCAS_CLIMB"));
        Assert.Equal(new[] { "TCAS: Traffic.", "TCAS: Climb. Fly vertical speed plus 1500 feet per minute." }, speech.All);
        Assert.Equal(new[] { "TCAS: Climb. Fly vertical speed plus 1500 feet per minute." }, speech.Interrupts);
    }

    // Final review I1: the advisory notes its time on the display gate, so a red display line within four seconds of it is
    // queued behind it, never cutting the vertical speed to fly. The advisory itself always interrupts.
    [Fact]
    public void A_red_line_just_after_a_resolution_advisory_is_queued()
    {
        var t0 = new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc);
        var gate = new A350InterruptGate();
        gate.Note(t0);
        Assert.False(gate.TryInterrupt(t0.AddSeconds(1)));
        Assert.True(gate.TryInterrupt(t0.AddSeconds(5)));

        // The definition notes it: an advisory leaves the gate shut, "Traffic" leaves it open.
        var noted = new A350InterruptGate();
        var speech = Definition(1500, noted, "A350_TCAS_CLIMB");
        Assert.Equal(new[] { "TCAS: Climb. Fly vertical speed plus 1500 feet per minute." }, speech.Interrupts);
        Assert.False(noted.TryInterrupt(DateTime.UtcNow));
        var open = new A350InterruptGate();
        Definition(1500, open, "A350_TCAS_TRAFFIC");
        Assert.True(open.TryInterrupt(DateTime.UtcNow));
    }

    [Fact]
    public void Clear_of_conflict_is_queued()
    {
        var tcas = new A350TcasCallouts();
        tcas.Deliver(Key("INI_TCAS_CLEAR"), 1, 0);
        Assert.Equal(("TCAS: Clear of conflict.", false), tcas.Flush(1000, 200));

        var speech = Definition(200, "A350_TCAS_CLEAR");
        Assert.Equal(new[] { "TCAS: Clear of conflict." }, speech.All);
        Assert.Empty(speech.Interrupts);
    }

    [Fact]
    public void Monitor_vertical_speed_interrupts()
    {
        var tcas = new A350TcasCallouts();
        tcas.Deliver(Key("INI_TCAS_MONITOR_VS"), 1, 0);
        Assert.Equal(("TCAS: Monitor vertical speed.", true), tcas.Flush(1000, 1500));

        var speech = Definition(0, "A350_TCAS_MONITOR_VS");
        Assert.Equal(new[] { "TCAS: Monitor vertical speed." }, speech.Interrupts);
    }
}
