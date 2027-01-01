using System.Globalization;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-10 Task C2: the aircraft's own crash window, asked every few seconds, is said once as it appears and heads every A350
/// display window while it shows ([A350-35]). The evaluation is scripted; the live one is the in-sim test plan's.</summary>
public class A350CrashPollTests
{
    // The committed fixture's captured lines (A350CrashWindowTests.Captured): automatic reporting on, the guide block not displayed.
    private static readonly string[] Captured =
    {
        "The WASM module has encountered a fatal error and stopped responding.",
        "If you are reporting this crash, include the manifest ID below with your report.",
        "Manifest ID",
        "1234567890",
        "Automatic reporting",
        "ENABLED",
        "This crash has been submitted automatically."
    };

    private static readonly string Answer = string.Join("\n", Captured);

    private const string Sentence = "The WASM module has encountered a fatal error and stopped responding. Manifest ID 1234567890. " +
                                    "This crash has been submitted automatically.";

    /// <summary>A poll whose evaluations answer, in turn, what the test queues: a text, null (no answer) or an exception (thrown).</summary>
    private sealed class Script
    {
        public readonly Queue<object?> Answers = new();
        public readonly List<string> Said = new();
        public int Asked;

        public A350CrashPoll Poll() => new(_ =>
        {
            Asked++;
            object? next = Answers.Count > 0 ? Answers.Dequeue() : null;
            if (next is Exception ex) throw ex;
            return Task.FromResult((string?)next);
        }, Said.Add);
    }

    private static async Task<A350CrashPoll> ShowingAsync()
    {
        var script = new Script();
        script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        return poll;
    }

    [Fact]
    public async Task A_shown_window_is_spoken_once()
    {
        var script = new Script();
        script.Answers.Enqueue("");
        script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        Assert.Empty(script.Said);
        Assert.False(poll.Showing);
        await poll.PollOnceAsync();
        Assert.Equal(new[] { Sentence }, script.Said);
        Assert.True(poll.Showing);
        Assert.Equal(Sentence, poll.Sentence);
    }

    [Fact]
    public async Task The_reporting_guides_address_is_in_the_windows_line_and_never_spoken()
    {
        const string address = "forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/";
        var script = new Script();
        script.Answers.Enqueue(Answer + "\nReporting guide\n" + address);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        Assert.Equal(new[] { Sentence }, script.Said);
        Assert.Equal(Sentence + " Reporting guide: " + address, poll.Sentence);
    }

    [Fact]
    public async Task A_window_that_stays_is_not_repeated()
    {
        var script = new Script();
        for (int i = 0; i < 4; i++) script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        for (int i = 0; i < 4; i++) await poll.PollOnceAsync();
        Assert.Equal(4, script.Asked);
        Assert.Equal(new[] { Sentence }, script.Said);
        Assert.Equal(Sentence, poll.Sentence);
    }

    [Fact]
    public async Task After_it_has_gone_a_new_one_is_spoken_again()
    {
        var script = new Script();
        script.Answers.Enqueue(Answer);
        script.Answers.Enqueue("");   // the aircraft loaded again: the window has gone
        script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        await poll.PollOnceAsync();
        Assert.False(poll.Showing);
        Assert.Null(poll.Sentence);
        await poll.PollOnceAsync();
        Assert.Equal(new[] { Sentence, Sentence }, script.Said);
        Assert.Equal(Sentence, poll.Sentence);
    }

    [Fact]
    public async Task No_answer_says_nothing_and_adds_no_first_line()
    {
        var script = new Script();
        script.Answers.Enqueue(null);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        Assert.Empty(script.Said);
        Assert.False(poll.Showing);
        Assert.Null(poll.Sentence);
        var rows = new[] { "FMA: SPEED", "Speed 250 knots" };
        Assert.Same(rows, A350DisplayRows.Headed(poll.Sentence, rows));

        // Not asked at all (no A350 flight) is no answer too.
        var asked = 0;
        var idle = new A350CrashPoll(_ => { asked++; return Task.FromResult<string?>(Answer); }, script.Said.Add, active: () => false);
        await idle.PollOnceAsync();
        Assert.Equal(0, asked);
        Assert.Empty(script.Said);
        Assert.Null(idle.Sentence);
    }

    [Fact]
    public async Task No_answer_while_it_shows_keeps_it_and_says_nothing_again()
    {
        var script = new Script();
        script.Answers.Enqueue(Answer);
        script.Answers.Enqueue(null);
        script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        for (int i = 0; i < 3; i++) await poll.PollOnceAsync();
        Assert.Equal(new[] { Sentence }, script.Said);
        Assert.Equal(Sentence, poll.Sentence);
    }

    [Fact]
    public async Task An_evaluation_that_throws_is_swallowed_and_tried_again()
    {
        var script = new Script();
        script.Answers.Enqueue(new InvalidOperationException("the debugger went away"));
        script.Answers.Enqueue(Answer);
        var poll = script.Poll();
        await poll.PollOnceAsync();
        Assert.Empty(script.Said);
        Assert.Null(poll.Sentence);
        await poll.PollOnceAsync();
        Assert.Equal(2, script.Asked);
        Assert.Equal(new[] { Sentence }, script.Said);
    }

    [Fact]
    public async Task The_loop_asks_at_a_slow_steady_rate_until_disposed()
    {
        Assert.InRange(A350CrashPoll.Interval, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
        var waits = new List<TimeSpan>();
        var twice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        A350CrashPoll? poll = null;
        poll = new A350CrashPoll(_ =>
        {
            if (Interlocked.Increment(ref asked) == 2) twice.TrySetResult();
            return Task.FromResult<string?>("");
        }, _ => { }, delay: (wait, ct) => { lock (waits) waits.Add(wait); return Task.Delay(1, ct); });
        poll.Start();
        await twice.Task.WaitAsync(TimeSpan.FromSeconds(10));
        poll.Dispose();
        lock (waits) Assert.All(waits, w => Assert.Equal(A350CrashPoll.Interval, w));
    }

    [Fact]
    public async Task A_poll_turn_that_finds_the_gate_taken_is_skipped_and_says_nothing()
    {
        var gate = new SemaphoreSlim(1, 1);
        var said = new List<string>();
        int asked = 0;
        var poll = new A350CrashPoll(_ => { asked++; return Task.FromResult<string?>(Answer); }, said.Add, gate: gate);
        gate.Wait();   // a click's view search holds the views
        await poll.PollOnceAsync();
        Assert.Equal(0, asked);
        Assert.Empty(said);
        Assert.Null(poll.Sentence);
        Assert.Equal(0, gate.CurrentCount);   // the click's turn is left as it was
        gate.Release();
        await poll.PollOnceAsync();   // the next turn asks again
        Assert.Equal(1, asked);
        Assert.Equal(new[] { Sentence }, said);
    }

    [Fact]
    public async Task A_view_search_is_never_made_to_wait_by_the_poll()
    {
        // Between turns the poll holds nothing: after an answer, a throw and no answer alike, a search takes the views at once.
        var gate = new SemaphoreSlim(1, 1);
        var answers = new Queue<object?>(new object?[] { Answer, new InvalidOperationException("gone"), null });
        bool heldWhileAsking = true;
        var poll = new A350CrashPoll(_ =>
        {
            heldWhileAsking &= gate.CurrentCount == 0;   // its own socket is in use only inside its turn
            var next = answers.Dequeue();
            if (next is Exception ex) throw ex;
            return Task.FromResult((string?)next);
        }, _ => { }, gate: gate);
        for (int i = 0; i < 3; i++)
        {
            await poll.PollOnceAsync();
            Assert.True(gate.Wait(0));
            gate.Release();
        }
        Assert.True(heldWhileAsking);

        // A click's search on the real gate starts at once, and a poll turn begun while it runs does not evaluate.
        int asked = 0;
        var realPoll = new A350CrashPoll(_ => { asked++; return Task.FromResult<string?>(Answer); }, _ => { });
        var searching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var search = A350UnitViews.InTurnAsync(async _ => { searching.SetResult(); await finish.Task; return 0; }, CancellationToken.None);
        Assert.True(searching.Task.IsCompleted);
        await realPoll.PollOnceAsync();
        Assert.Equal(0, asked);
        finish.SetResult();
        await search;
        await realPoll.PollOnceAsync();
        Assert.Equal(1, asked);
    }

    [Fact]
    public void Only_an_answer_with_the_mark_is_the_scripts_own()
    {
        Assert.Null(A350CrashView.Answer(null));
        Assert.Null(A350CrashView.Answer(""));   // the debugger did not answer, or the view holds another instrument
        Assert.Null(A350CrashView.Answer("TypeError: undefined is not a function"));   // a script that threw
        Assert.Equal("", A350CrashView.Answer(A350CrashView.Mark));
        Assert.Equal(Answer, A350CrashView.Answer(A350CrashView.Mark + Answer));
    }

    // Final review M4: a found view that answers without the mark (a script that throws there, a page changed by an update) is dropped
    // and searched for again only after the same wait as a search that found nothing, never at every poll (each search asks every
    // WasmInstrument page while the poll holds the views' gate, and clicks wait behind it).
    [Fact]
    public async Task A_view_that_answers_without_its_mark_is_searched_for_again_only_after_the_wait()
    {
        var now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        int searches = 0;
        var views = Enum.GetValues<A350Unit>().ToDictionary(u => u, u => new A350UnitView(u, "VCockpit4" + (int)u + " - WasmInstrument", 145 + (int)u, 1644, 1024));
        var view = new A350CrashView(_ =>
            {
                searches++;
                return Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(views);
            },
            (_, _, _) => Task.FromResult<string?>("TypeError: undefined is not a function"), () => now);

        Assert.Null(await view.ReadAsync(CancellationToken.None));
        Assert.Equal(1, searches);
        now += A350CrashPoll.Interval;   // the next poll: no new search
        Assert.Null(await view.ReadAsync(CancellationToken.None));
        Assert.Equal(1, searches);
        now += TimeSpan.FromSeconds(10);   // the wait over: searched again
        Assert.Null(await view.ReadAsync(CancellationToken.None));
        Assert.Equal(2, searches);
    }

    [Fact]
    public void The_view_script_is_guarded_by_its_guid_in_invariant_digits()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string js = A350CrashView.Js(12345);
            Assert.Contains("!=='12345')return ''", js);
            Assert.Contains("'" + A350CrashView.Mark + "'+(", js);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    // ---- the display windows ----

    private static A350DrawCapture Draw() => new("EFIS", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);

    private sealed class NoRows : IA350WindowRows
    {
        public string? State(string row) => null;
        public void Press(string row, double value = 1) { }
        public void Toggle(string row) { }
        public void Type(string row, string text) { }
    }

    private static string[] WindowRows(string? crash, A350DrawCapture? capture, bool dark, string? said, params string[] lines)
    {
        var feed = new A350DisplayFeed(_ => capture, _ => Task.FromResult<A350DrawCapture?>(null), _ => dark, (_, _) => lines)
        {
            Said = _ => said,
            Crash = () => crash,
        };
        using var form = new A350DisplayWindow("PFD", feed, new NoRows());
        form.StartLive();
        return form.Controls.OfType<DisplayListBox>().Single().Items.Cast<string>().ToArray();
    }

    [Fact]
    public async Task While_it_shows_every_display_window_starts_with_the_sentence()
    {
        var poll = await ShowingAsync();
        string crash = poll.Sentence!;
        Assert.Equal(Sentence, crash);

        // PFD, E/WD, SD, ISIS and SND (one window class): ahead of the frozen rows, of where it is shown, of dark and of not shown.
        Assert.Equal(new[] { crash, "FMA: SPEED", "Speed 250 knots" }, WindowRows(crash, Draw(), false, null, "FMA: SPEED", "Speed 250 knots"));
        Assert.Equal(new[] { crash, "On the center lower screen.", "FMA: SPEED" }, WindowRows(crash, Draw(), false, "On the center lower screen.", "FMA: SPEED"));
        Assert.Equal(new[] { crash, IniBuildsA350Definition.DarkScreen }, WindowRows(crash, Draw(), true, null, "FMA: SPEED"));
        Assert.Equal(new[] { crash, A350ScreenReading.NotShown }, WindowRows(crash, null, false, A350ScreenReading.NotShown));

        // The ND: a line with nothing to press, so every row keeps its line.
        var nd = A350NdWindow.PageLines(Draw(), dark: false, said: "On the outer left screen.", crash: crash);
        Assert.Equal(crash, nd.Shown[0]);
        Assert.Equal("On the outer left screen.", nd.Shown[1]);
        Assert.Equal(nd.Shown.Count, nd.Lines.Count);
        Assert.True(nd.Lines[0].ClickX < 0);
        Assert.Equal(new[] { crash, IniBuildsA350Definition.DarkScreen }, A350NdWindow.PageLines(null, dark: true, crash: crash).Shown);
        Assert.Equal(new[] { crash, IniBuildsA350Definition.NotAvailableYet }, A350NdWindow.PageLines(null, dark: false, crash: crash).Shown);

        // The MFD: the same, ahead of where it is shown.
        var mfd = A350MfdWindow.PageLines(Draw(), dark: false, noDisplay: A350ScreenReading.NotShown, crash: crash);
        Assert.Equal(new[] { crash, A350ScreenReading.NotShown }, mfd.Shown);
        Assert.Equal(new[] { crash, IniBuildsA350Definition.DarkScreen }, A350MfdWindow.PageLines(Draw(), dark: true, crash: crash).Shown);
        Assert.Equal(new[] { crash, IniBuildsA350Definition.NotAvailableYet }, A350MfdWindow.PageLines(null, dark: false, crash: crash).Shown);

        // The mailbox.
        Assert.Equal(new[] { crash, IniBuildsA350Definition.NotAvailableYet }, A350MailboxWindow.PageLines(null, crash).Shown);
        var dark = new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.Off, true, null);
        var mailbox = A350MailboxWindow.PageLines(dark, crash);
        Assert.Equal(new[] { crash, IniBuildsA350Definition.DarkScreen }, mailbox.Shown);
        Assert.Empty(mailbox.Lines);   // nothing to press, the sentence included

        // The RMP's list.
        Assert.Equal(new[] { crash, "VHF1 118.700" }, A350RmpWindow.ListRows(new[] { "VHF1 118.700" }, crash));

        // The status display: after its name, before its lines.
        var a350 = new IniBuildsA350Definition { CrashPoll = poll };
        var d = IniBuildsA350Definition.DisplayPanels[0];
        Assert.Equal(d.Panel + "\r\n" + crash + "\r\n" + IniBuildsA350Definition.NotAvailableYet, a350.DisplayText(d));
    }

    [Fact]
    public void Without_it_the_first_line_is_unchanged()
    {
        Assert.Equal(new[] { "FMA: SPEED", "Speed 250 knots" }, WindowRows(null, Draw(), false, null, "FMA: SPEED", "Speed 250 knots"));
        Assert.Equal(new[] { "On the center lower screen.", "FMA: SPEED" }, WindowRows(null, Draw(), false, "On the center lower screen.", "FMA: SPEED"));
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, WindowRows(null, Draw(), true, null));

        var nd = A350NdWindow.PageLines(Draw(), dark: false, said: "On the outer left screen.");
        Assert.Equal("On the outer left screen.", nd.Shown[0]);
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, A350NdWindow.PageLines(null, dark: true).Shown);
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, A350MfdWindow.PageLines(Draw(), dark: true).Shown);
        Assert.Equal(new[] { IniBuildsA350Definition.NotAvailableYet }, A350MailboxWindow.PageLines(null).Shown);
        var rmp = new[] { "VHF1 118.700" };
        Assert.Same(rmp, A350RmpWindow.ListRows(rmp, null));

        var a350 = new IniBuildsA350Definition { CrashPoll = new A350CrashPoll(_ => Task.FromResult<string?>(null), _ => { }) };
        var d = IniBuildsA350Definition.DisplayPanels[0];
        Assert.Equal(d.Panel + "\r\n" + IniBuildsA350Definition.NotAvailableYet, a350.DisplayText(d));
    }
}
