using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// A reading can span two A350 frames and show a half-updated screen [A350-2]: a value read from a screen is
// taken only once two reads in a row agree, so a torn frame is never announced.
public class A350DisplayServiceTests
{
    [Fact]
    public void A_value_is_taken_after_two_agreeing_reads()
    {
        var s = new A350StableValue<string>();
        Assert.False(s.Offer("PARK BRK", out _));          // first sight
        Assert.True(s.Offer("PARK BRK", out var v));       // confirmed
        Assert.Equal("PARK BRK", v);
        Assert.False(s.Offer("PARK BRK", out _));          // unchanged: nothing new
        Assert.Equal("PARK BRK", s.Current);
    }

    [Fact]
    public void A_one_read_flicker_is_never_taken()
    {
        var s = new A350StableValue<string>();
        s.Offer("A", out _); s.Offer("A", out _);
        Assert.False(s.Offer("garbage", out _));           // a torn frame
        Assert.False(s.Offer("A", out _));                 // back to what was taken: nothing new
        Assert.Equal("A", s.Current);
        Assert.False(s.Offer("B", out _));
        Assert.True(s.Offer("B", out var v));
        Assert.Equal("B", v);
    }

    [Fact]
    public void Reset_forgets_what_was_taken()
    {
        var s = new A350StableValue<int>();
        s.Offer(1, out _); s.Offer(1, out _);
        s.Reset();
        Assert.False(s.HasValue);
        Assert.False(s.Offer(1, out _));
        Assert.True(s.Offer(1, out _));
    }

    [Fact]
    public void The_status_is_spoken_in_plain_words()
    {
        Assert.Equal("A350 displays getting ready", A350DisplayStatus.GettingReady);
        Assert.Equal("A350 displays ready", A350DisplayStatus.Ready);
        Assert.Equal("A350 displays not available: the display component is not installed",
            A350DisplayStatus.NotAvailable("the display component is not installed"));
    }
}

public class A350FactsMismatchWordsTests
{
    [Theory]
    [InlineData(true, false, "MSFSBA does not match this A350 version yet: pause alerts off")]
    [InlineData(false, true, "MSFSBA does not match this A350 version yet: display values may be wrong")]
    [InlineData(true, true, "MSFSBA does not match this A350 version yet: pause alerts off, display values may be wrong")]
    public void The_sentence_names_what_is_lost(bool pause, bool values, string spoken) =>
        Assert.Equal(spoken, A350DisplayStatus.FactsMismatch(pause, values));
}

/// <summary>The display service's preparation, on a scripted component (review 2026-10-29).</summary>
public class A350DisplayServicePrepareTests
{
    private static void WaitPrepared(A350DisplayService service)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (service.State == A350DisplayState.Preparing && DateTime.UtcNow < until)
            Thread.Sleep(20);
    }

    /// <summary>The state is set before its sentence is said (on the worker): waits for the sentence itself.</summary>
    private static void WaitSaid(List<string> spoken, Func<string, bool> line)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until)
        {
            lock (spoken)
                if (spoken.Any(line)) return;
            Thread.Sleep(20);
        }
    }

    // Any failure leaves the displays unavailable and says so: one past the types caught left the service "Preparing" for good,
    // saying nothing, while the monitors polled null. What the component did not put in words is said as an error, never its text.
    [Fact]
    public void An_unexpected_error_leaves_the_displays_unavailable_and_says_so()
    {
        var spoken = new List<string>();
        using var service = new A350DisplayService { CreateEngine = () => new A350FakeEngine { PrepareWith = _ => throw new IndexOutOfRangeException("internal") } };
        service.Spoken += line => { lock (spoken) spoken.Add(line); };
        service.Start();
        WaitPrepared(service);
        Assert.Equal(A350DisplayState.Unavailable, service.State);
        WaitSaid(spoken, _ => true);
        lock (spoken) Assert.Equal(new[] { "A350 displays not available: an error in the display component, written to the log" }, spoken);
    }

    [Fact]
    public void An_old_package_makes_the_service_unavailable_with_the_sentence()
    {
        const string tooOld = "This A350 is version 1.2.8. Blind Assist needs version 2 or later.";
        using var service = new A350DisplayService { CreateEngine = () => new A350FakeEngine { PrepareWith = _ => throw new A350EngineException(tooOld) } };
        service.Start();
        WaitPrepared(service);
        Assert.Equal(A350DisplayState.Unavailable, service.State);
        Assert.Equal(tooOld, service.Reason);
    }

    // A build from the public source has no display component: said like any other reason, and the aircraft works without it.
    [Fact]
    public void A_build_without_the_component_says_so()
    {
        string empty = Path.Combine(Path.GetTempPath(), "a350service-" + Guid.NewGuid().ToString("N"));
        var spoken = new List<string>();
        using var service = new A350DisplayService { CreateEngine = () => A350EngineLoader.Load(empty).Create(null!) };
        service.Spoken += line => { lock (spoken) spoken.Add(line); };
        service.Start();
        WaitPrepared(service);
        Assert.Equal((A350DisplayState.Unavailable, A350EngineLoader.Missing), (service.State, service.Reason));
        WaitSaid(spoken, _ => true);
        lock (spoken) Assert.Equal(new[] { "A350 displays not available: this build of MSFSBA has no A350 display component" }, spoken);
    }

    // The first preparation for an A350 version takes a while and is said, getting ready and ready; a quick one says nothing.
    [Theory]
    [InlineData(true, new[] { A350DisplayStatus.GettingReady, A350DisplayStatus.Ready })]
    [InlineData(false, new string[0])]
    public async Task Only_a_long_preparation_is_said(bool takesLong, string[] said)
    {
        var spoken = new List<string>();
        using var service = new A350DisplayService { CreateEngine = () => new A350FakeEngine { PrepareWith = gettingReady => { if (takesLong) gettingReady(); return takesLong; } } };
        service.Spoken += line => { lock (spoken) spoken.Add(line); };
        service.Start();
        WaitPrepared(service);
        Assert.NotNull(await service.DrawAsync(("FCU", 0)));   // drawn after the preparation's sentences
        lock (spoken) Assert.Equal(said, spoken);
    }

    // The answers the displays ask for reach the component whether they were set before it existed or after.
    [Fact]
    public async Task The_answers_reach_the_component()
    {
        var engine = new A350FakeEngine();
        using var service = new A350DisplayService { CreateEngine = () => engine };
        service.AVarAnswer = _ => 29.92;
        service.Start();
        service.CalcStringAnswer = _ => "ILS";
        await service.DrawAsync(("FCU", 0));
        Assert.Equal((29.92, "ILS"), (engine.AVarAnswer("KOHLSMAN SETTING HG:1|inches of mercury"), engine.CalcStringAnswer("(A:NAV IDENT:2, String)")));
    }

    // An A350 update while MSFSBA stayed open: found again, the component is prepared again before anything is read.
    [Fact]
    public async Task An_aircraft_that_changed_is_prepared_again()
    {
        int prepared = 0;
        var engine = new A350FakeEngine();
        engine.PrepareWith = _ => { prepared++; engine.AircraftChanged = false; return false; };
        using var service = new A350DisplayService { CreateEngine = () => engine };
        service.Start();
        Assert.NotNull(await service.DrawAsync(("FCU", 0)));
        Assert.Equal(1, prepared);

        engine.Attached = false;        // the aircraft reloaded, updated meanwhile
        engine.AircraftChanged = true;
        Assert.Null(await service.DrawAsync(("FCU", 0)));
        Assert.Equal(2, prepared);
        Assert.NotNull(await service.DrawAsync(("FCU", 0)));
        Assert.Equal(2, prepared);
    }

    // Whole-branch review (2026-11-13): a start that failed (the A350 being replaced by an update as MSFSBA started) was final
    // for the session: the displays stayed dead until an aircraft switch. It is tried again at a draw asked once RetryAfter has
    // passed; the same reason is said once, and "ready" when it comes good.
    [Fact]
    public async Task A_start_that_failed_is_tried_again_and_comes_good()
    {
        bool updating = true;
        var now = new DateTime(2026, 11, 13, 12, 0, 0, DateTimeKind.Utc);
        var spoken = new List<string>();
        var engine = new A350FakeEngine { PrepareWith = _ => Volatile.Read(ref updating) ? throw new A350EngineException("the A350's files could not be read") : false };
        using var service = new A350DisplayService { CreateEngine = () => engine, Clock = () => now };
        service.Spoken += line => { lock (spoken) spoken.Add(line); };
        service.Start();
        WaitPrepared(service);
        Assert.Equal(A350DisplayState.Unavailable, service.State);

        Assert.Null(await service.DrawAsync(("FCU", 0)));   // not yet: a draw is asked twice a second
        Assert.Equal(A350DisplayState.Unavailable, service.State);

        now += A350DisplayService.RetryAfter;
        Assert.Null(await service.ReadAsync(A350Screen.CaptainPfd));   // a read by screen tries again too, and fails the same way: said once
        WaitPrepared(service);
        Assert.Equal(A350DisplayState.Unavailable, service.State);
        var reason = service.Reason;
        Assert.NotNull(reason);

        Volatile.Write(ref updating, false);   // the update has finished
        now += A350DisplayService.RetryAfter;
        await service.DrawAsync(("FCU", 0));
        // Final review I1: the reason is kept through a retry (the windows keep saying it while the state is Preparing a moment)...
        if (service.State == A350DisplayState.Preparing) Assert.Equal(reason, service.Reason);
        WaitPrepared(service);
        Assert.True(service.State == A350DisplayState.Ready, "not ready: " + service.Reason);
        Assert.Null(service.Reason);   // ...and cleared once the displays are ready: no window says a refusal that no longer holds
        WaitSaid(spoken, l => l == A350DisplayStatus.Ready);
        lock (spoken)
        {
            Assert.Single(spoken, l => l.StartsWith("A350 displays not available: ", StringComparison.Ordinal));
            Assert.Contains(A350DisplayStatus.Ready, spoken);
        }
    }

    // Whole-branch review: an answer set, or a draw asked, as the service is disposed threw out of the caller (the queue takes
    // no more). It is dropped.
    [Fact]
    public async Task What_is_asked_of_a_disposed_service_is_dropped()
    {
        var service = new A350DisplayService { CreateEngine = () => new A350FakeEngine() };
        service.Start();
        service.Dispose();
        service.AVarAnswer = _ => 1;
        service.CalcStringAnswer = _ => "X";
        Assert.Null(await service.DrawAsync(("FCU", 0)));
        Assert.Null(await service.ReadAsync(A350Screen.CaptainPfd));
        Assert.Null(await service.UnitsAsync());
    }

    // A first preparation that finished after the pilot switched aircraft said "A350 displays ready" over the next one.
    // Nothing is said once the service is disposed.
    [Fact]
    public void Nothing_is_said_after_the_service_is_disposed()
    {
        var spokenAfter = new List<string>();
        bool disposed = false;
        using var preparing = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var engine = new A350FakeEngine { PrepareWith = _ => { preparing.Set(); goOn.Wait(TimeSpan.FromSeconds(10)); return true; } };
        var service = new A350DisplayService { CreateEngine = () => engine };
        service.Spoken += line => { if (Volatile.Read(ref disposed)) lock (spokenAfter) spokenAfter.Add(line); };
        service.Start();
        Assert.True(preparing.Wait(TimeSpan.FromSeconds(10)));
        service.Dispose();
        Volatile.Write(ref disposed, true);
        goOn.Set();
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!engine.Disposed && DateTime.UtcNow < until) Thread.Sleep(20);   // the worker's last job
        Assert.True(engine.Disposed);
        lock (spokenAfter)
            Assert.Empty(spokenAfter);
    }
}

/// <summary>What the service hands on of a reading besides its displays, and the component's own check of it [A350-15].</summary>
public class A350DisplayServiceReadsTests
{
    private static (A350DisplayService Service, List<string> Said, List<A350SimPause> Pauses) Service(A350FakeEngine engine)
    {
        DateTime now = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);
        var service = new A350DisplayService(engine) { Clock = () => now = now.AddSeconds(3), LVarCached = _ => 0, StreamedLVars = new[] { "INI_IS_PAUSED" } };
        var said = new List<string>();
        var pauses = new List<A350SimPause>();
        service.Spoken += said.Add;
        service.PauseRead += pauses.Add;
        return (service, said, pauses);
    }

    [Fact]
    public async Task Each_draw_hands_on_what_the_reading_holds()
    {
        var engine = new A350FakeEngine
        {
            TakeoffSpeeds = new A350TakeoffSpeeds(139, 139, 145, 67), Minimums = new A350Minimums(350, 0),
            BtvRollout = new A350BtvRollout(25.24, 55.38, 3900, 2087, 500, 60, 1), Pause = new A350SimPause(false, 0),
        };
        using var service = new A350DisplayService(engine);
        var read = new List<object>();
        service.TakeoffSpeedsRead += s => read.Add(s);
        service.MinimumsRead += m => read.Add(m);
        service.BtvRead += b => read.Add(b);
        service.PauseRead += p => read.Add(p);
        await service.DrawAsync(("FCU", 0));
        Assert.Equal(new object[] { engine.TakeoffSpeeds, engine.Minimums, engine.BtvRollout, engine.Pause }, read);

        // What a reading does not hold is not handed on.
        read.Clear();
        (engine.TakeoffSpeeds, engine.Minimums, engine.BtvRollout, engine.Pause) = (null, null, null, null);
        await service.DrawAsync(("FCU", 0));
        Assert.Empty(read);
    }

    [Fact]
    public async Task A_pause_out_of_step_is_said_once_and_no_longer_handed_on()
    {
        int checks = 0;
        var engine = new A350FakeEngine { Pause = new A350SimPause(true, 1), CheckWith = (_, _, _) => ++checks == 4 ? A350Mismatch.Pause : A350Mismatch.None };
        var (service, said, pauses) = Service(engine);
        using (service)
        {
            for (int n = 0; n < 8; n++) await service.DrawAsync(("FCU", 0));
            Assert.Equal(4, pauses.Count);   // until the component decides, everything reads as today
            Assert.Equal(new[] { "MSFSBA does not match this A350 version yet: pause alerts off" }, said);
        }
    }

    [Fact]
    public async Task Values_out_of_step_are_said_and_the_displays_keep_reading()
    {
        int checks = 0;
        IReadOnlySet<string>? streamed = null;
        var engine = new A350FakeEngine
        {
            Pause = new A350SimPause(false, 0),
            CheckWith = (names, _, _) => { streamed = names; return ++checks == 2 ? A350Mismatch.Values : A350Mismatch.None; },
        };
        var (service, said, pauses) = Service(engine);
        using (service)
        {
            for (int n = 0; n < 4; n++) Assert.True(Assert.Single((await service.DrawAsync(("FCU", 0)))!).Ok);
            Assert.Equal(new[] { "MSFSBA does not match this A350 version yet: display values may be wrong" }, said);
            Assert.Equal(4, pauses.Count);
            Assert.Equal(new[] { "INI_IS_PAUSED" }, streamed);
        }
    }

    // A reading replaced by a fresh one is not checked: what its draws asked belongs to neither alone.
    [Fact]
    public async Task A_draw_tried_again_checks_nothing()
    {
        int checks = 0;
        var engine = new A350FakeEngine { DrawWith = (taken, display, _) => taken == 1 ? A350FakeEngine.Failed(display) : A350FakeEngine.Drawn(display),
            CheckWith = (_, _, _) => { checks++; return A350Mismatch.None; } };
        var (service, _, _) = Service(engine);
        using (service)
        {
            await service.DrawAsync(("FCU", 0));
            Assert.Equal((2, 0), (engine.Taken, checks));
            await service.DrawAsync(("FCU", 0));
            Assert.Equal((3, 1), (engine.Taken, checks));
        }
    }

    // Live 2026-12-25: a flight left for the main menu took its displays away one after the other, and "A350 refuel panel display
    // cannot be read at the moment" was said over the menu. In a flight it is said; the next flight counts from its own start.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_display_gone_with_its_flight_is_not_said(bool ticks)
    {
        bool flight = true;
        var engine = new A350FakeEngine { DrawWith = (_, display, _) => A350FakeEngine.Failed(display) };
        DateTime now = new(2026, 12, 25, 23, 52, 47, DateTimeKind.Utc);
        var said = new List<string>();
        using var service = new A350DisplayService(engine) { Clock = () => now, A350Flight = () => flight };
        service.Spoken += said.Add;
        async Task Read(int times)
        {
            for (int n = 0; n < times; n++, now = now.AddSeconds(3))
                if (ticks) await service.ReadAsync(Array.Empty<A350Screen>(), new[] { ("FCU", 0) });
                else await service.DrawAsync(("FCU", 0));
        }

        await Read(3);        // six seconds of failures in the flight
        flight = false;
        await Read(20);
        flight = true;
        await Read(3);        // and six in the next one
        Assert.Empty(said);
        await Read(3);
        Assert.Equal(new[] { A350DisplayStatus.Unreadable("FCU", 0) }, said);
    }

    // The A350 is looked for again when it is gone, never more often than A350ReaderStatus allows.
    [Fact]
    public async Task A_look_that_finds_nothing_is_not_repeated_at_once()
    {
        var engine = new A350FakeEngine { Attached = false, AttachWith = () => A350ReaderFailure.NotFound };
        using var service = new A350DisplayService(engine) { A350Flight = () => false };
        Assert.Null(await service.DrawAsync(("FCU", 0)));
        Assert.Null(await service.ReadAsync(A350Screen.CaptainPfd));
        Assert.Equal((1, 0), (engine.Attaches, engine.Taken));
    }

    [Fact]
    public async Task The_exits_and_the_runways_come_from_a_fresh_reading()
    {
        var engine = new A350FakeEngine { Exits = new A350LandingExits("KBOS", "22L", Array.Empty<A350ExitLine>()) };
        using var service = new A350DisplayService(engine);
        Assert.Same(engine.Exits, await service.LandingExitsAsync());
        Assert.Null(await service.ArrivalRunwaysAsync());
        Assert.Equal(2, engine.Taken);
    }
}
