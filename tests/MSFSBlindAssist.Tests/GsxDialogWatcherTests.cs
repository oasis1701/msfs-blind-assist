using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="GsxDialogWatcher"/>: the poll that feeds the tracker, the events it posts, the
/// gsx.log lines it writes and the answer it forwards. The source is faked; the real one needs
/// a simulator.
/// </summary>
public class GsxDialogWatcherTests
{
    private sealed class FakeSource : IGsxDialogSource
    {
        private readonly object _gate = new();
        private readonly List<string> _calls = new();

        public bool? Page = true;
        public string ReadJson = "";
        public GsxDialogAnswerResult AnswerResult = GsxDialogAnswerResult.Ok;
        public bool Throw;
        public bool AnswerNeverReturns;
        // When set, a read or an answer does not come back until the test completes it.
        public TaskCompletionSource<string>? HeldRead;
        public TaskCompletionSource<GsxDialogAnswerResult>? HeldAnswer;
        public CancellationToken AnswerToken;
        public (int Number, string? Text, string Answer, int? Choice, IReadOnlyList<string> Values)? Answered;
        public readonly TaskCompletionSource CalledTwice = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string[] Calls { get { lock (_gate) return _calls.ToArray(); } }

        private void Note(string call)
        {
            lock (_gate)
            {
                _calls.Add(call);
                if (_calls.Count >= 2) CalledTwice.TrySetResult();
            }
            if (Throw) throw new InvalidOperationException("boom");
        }

        public Task<bool?> IsDialogPagePresentAsync(CancellationToken ct)
        {
            Note("page");
            return Task.FromResult(Page);
        }

        public Task<string> ReadAsync(CancellationToken ct)
        {
            Note("read");
            return HeldRead?.Task ?? Task.FromResult(ReadJson);
        }

        public Task<GsxDialogAnswerResult> AnswerAsync(
            int number, string? text, string answer, int? choice, IReadOnlyList<string> values, CancellationToken ct)
        {
            Note("answer");
            Answered = (number, text, answer, choice, values);
            AnswerToken = ct;
            // A simulator that stopped answering: the call never comes back and ignores its token.
            if (AnswerNeverReturns) return new TaskCompletionSource<GsxDialogAnswerResult>().Task;
            return HeldAnswer?.Task ?? Task.FromResult(AnswerResult);
        }
    }

    private sealed class Rig
    {
        public readonly FakeSource Source = new();
        public readonly List<(GsxDialogChange Change, GsxDialog? Dialog, string Plain)> Events = new();
        public readonly List<GsxDialog> NotTaken = new();
        public readonly List<string> Log = new();
        public readonly List<Action> Posted = new();
        public bool GsxAvailable = true;
        public bool RunPostedInline = true;
        // The watcher's clock, in milliseconds: a test moves it, nothing else does.
        public long Now = 1_000_000;
        public readonly GsxDialogWatcher Watcher;

        public Rig()
        {
            Watcher = new GsxDialogWatcher(
                Source,
                () => GsxAvailable,
                action => { if (RunPostedInline) action(); else Posted.Add(action); },
                line => { lock (Log) Log.Add(line); });
            Watcher.Clock = () => Now;
            Watcher.DialogChanged += (change, dialog, plain) => Events.Add((change, dialog, plain));
            Watcher.AnswerNotTaken += dialog => NotTaken.Add(dialog);
        }

        public Task Poll() => Watcher.PollOnceAsync(CancellationToken.None);

        /// <summary>Opens the EGLL choice dialog and presses its OK: the page takes the answer.</summary>
        public async Task OpenAndAnswer()
        {
            Source.ReadJson = Choice;
            await Poll();
            Assert.Equal(GsxDialogAnswerResult.Ok, await Watcher.AnswerAsync(Watcher.Current!, "ok", 0, []));
        }

        public GsxDialogChange[] Changes => Events.Select(e => e.Change).ToArray();
    }

    private static readonly string Choice = GsxDialogTests.EgllJson;
    private const string UnreadableJson = "{\"present\":true,\"unreadable\":true,\"plain\":\"Odd layout\",\"html\":\"<p>Odd layout</p>\"}";

    [Fact]
    public async Task A_dialog_is_reported_opened_once_then_closed()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;

        await rig.Poll();
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        Assert.Equal(1, rig.Events[0].Dialog!.Number);
        Assert.Equal(1, rig.Watcher.Current!.Number);

        rig.Source.Page = false;
        await rig.Poll();
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
        Assert.Equal(1, rig.Events[1].Dialog!.Number);
        Assert.Null(rig.Watcher.Current);
        Assert.Equal(2, rig.Log.Count);
        Assert.StartsWith("ev=dialog what=opened kind=blocking n=1 ", rig.Log[0]);
        Assert.Equal("ev=dialog what=closed n=1", rig.Log[1]);
    }

    // GDLG-12: the reader takes the cursor off GSX's own text field and says so on that one read.
    private static readonly string InputsTookCursor =
        GsxDialogTests.InputsJson.Replace("\"plain\":", "\"cursorOff\":true,\"plain\":");

    [Fact]
    public async Task Taking_the_cursor_off_GSXs_text_field_is_logged_once_after_the_opened_line()
    {
        var rig = new Rig();
        rig.Source.ReadJson = InputsTookCursor;
        await rig.Poll();
        rig.Source.ReadJson = GsxDialogTests.InputsJson;
        await rig.Poll();

        Assert.Equal(2, rig.Log.Count);
        Assert.StartsWith("ev=dialog what=opened kind=blocking n=4 ", rig.Log[0]);
        Assert.Equal("ev=dialog what=cursor-off n=4", rig.Log[1]);
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
    }

    [Fact]
    public async Task The_cursor_taken_off_on_a_later_read_is_logged_and_changes_nothing_for_the_window()
    {
        // GSX focused its field only after the first read.
        var rig = new Rig();
        rig.Source.ReadJson = GsxDialogTests.InputsJson;
        await rig.Poll();
        rig.Source.ReadJson = InputsTookCursor;
        await rig.Poll();

        Assert.Equal(2, rig.Log.Count);
        Assert.Equal("ev=dialog what=cursor-off n=4", rig.Log[1]);
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
    }

    [Fact]
    public async Task The_cursor_off_line_is_written_once_however_often_the_reader_reports_it()
    {
        // The reader says it on every read of that dialog, so a read that was lost (cut at its
        // time limit, or dropped because an answer overlapped it) cannot take the line with it.
        var rig = new Rig();
        rig.Source.ReadJson = InputsTookCursor;
        await rig.Poll();
        await rig.Poll();
        await rig.Poll();

        Assert.Equal(2, rig.Log.Count);
        Assert.Equal("ev=dialog what=cursor-off n=4", rig.Log[1]);
    }

    [Fact]
    public async Task The_cursor_off_line_survives_the_read_that_took_the_cursor_off_being_lost()
    {
        var rig = new Rig();
        rig.Source.ReadJson = GsxDialogTests.InputsJson;
        await rig.Poll();
        // The read in which the page took the cursor off never came back.
        rig.Source.ReadJson = "";
        await rig.Poll();
        rig.Source.ReadJson = InputsTookCursor;
        await rig.Poll();

        Assert.Equal("ev=dialog what=cursor-off n=4", rig.Log[^1]);
        Assert.Single(rig.Log, line => line.Contains("what=cursor-off"));
    }

    [Fact]
    public async Task A_dialog_with_the_same_number_after_a_close_gets_its_own_cursor_off_line()
    {
        // GSX restarted and counts from 1 again.
        var rig = new Rig();
        rig.Source.ReadJson = InputsTookCursor;
        await rig.Poll();
        rig.Source.Page = false;
        await rig.Poll();
        rig.Source.Page = true;
        await rig.Poll();

        Assert.Equal(2, rig.Log.Count(line => line == "ev=dialog what=cursor-off n=4"));
    }

    [Fact]
    public async Task A_readable_dialog_that_turns_unreadable_is_logged_as_closed()
    {
        // Its window closes then, so its opened line must not stay without a closed one.
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        rig.Source.ReadJson = UnreadableJson;
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Unreadable }, rig.Changes);
        Assert.Equal(3, rig.Log.Count);
        Assert.Equal("ev=dialog what=closed n=1", rig.Log[1]);
        Assert.StartsWith("ev=dialog what=unreadable ", rig.Log[2]);
    }

    [Fact]
    public async Task The_page_is_not_read_while_it_is_not_listed()
    {
        var rig = new Rig();
        rig.Source.Page = false;

        await rig.Poll();

        Assert.Equal(new[] { "page" }, rig.Source.Calls);
        Assert.Empty(rig.Events);
    }

    [Fact]
    public async Task GSX_not_available_never_touches_the_source()
    {
        var rig = new Rig { GsxAvailable = false };
        rig.Source.ReadJson = Choice;

        await rig.Poll();

        Assert.Empty(rig.Source.Calls);
        Assert.Empty(rig.Events);
    }

    [Fact]
    public async Task A_dropped_GSX_connection_keeps_the_dialog_the_sim_still_shows()
    {
        // GSX's connection (port 8744) can drop for a second and come back while its dialog
        // stays on screen. Closing the window then, and reopening it a poll later, would throw
        // away what the pilot typed and could put a key meant for the old window into the new
        // one. With a dialog on record, only the sim's page list says it is gone.
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.GsxAvailable = false;
        await rig.Poll();
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        Assert.Equal(1, rig.Watcher.Current!.Number);
        Assert.Equal(new[] { "page", "read", "page", "read", "page", "read" }, rig.Source.Calls);
        Assert.Single(rig.Log);
    }

    [Fact]
    public async Task With_GSX_away_the_dialog_closes_once_the_sim_stops_listing_its_page()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.GsxAvailable = false;
        rig.Source.Page = false;
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
        Assert.Null(rig.Watcher.Current);

        // Nothing is on record any more, so with GSX still away nobody looks for a new dialog.
        int callsBefore = rig.Source.Calls.Length;
        await rig.Poll();
        Assert.Equal(callsBefore, rig.Source.Calls.Length);
    }

    [Fact]
    public async Task A_dropped_GSX_connection_keeps_an_unreadable_dialog_on_record()
    {
        // Else the "closed" and a fresh "unreadable" follow each other, and the pilot hears the
        // same unreadable dialog announced again.
        var rig = new Rig();
        rig.Source.ReadJson = UnreadableJson;
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) await rig.Poll();
        Assert.Equal(new[] { GsxDialogChange.Unreadable }, rig.Changes);

        rig.GsxAvailable = false;
        await rig.Poll();
        rig.GsxAvailable = true;
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Unreadable }, rig.Changes);
    }

    [Fact]
    public async Task An_unreachable_debugger_changes_nothing()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.Source.Page = null;
        await rig.Poll();
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        Assert.NotNull(rig.Watcher.Current);
        Assert.Single(rig.Log);
    }

    [Fact]
    public async Task A_source_that_throws_does_not_end_the_loop()
    {
        var rig = new Rig();
        rig.Source.Throw = true;

        rig.Watcher.Start();
        rig.Watcher.Start();
        var done = await Task.WhenAny(rig.Source.CalledTwice.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        rig.Watcher.Stop();
        rig.Watcher.Stop();

        Assert.Same(rig.Source.CalledTwice.Task, done);
        Assert.Empty(rig.Events);
        rig.Watcher.Dispose();
    }

    [Fact]
    public async Task Answering_passes_number_text_choice_and_values_and_logs_no_value()
    {
        var rig = new Rig();
        var dialog = GsxDialogSample.Dialog(4, "Flight Info", "Enter flight details:", inputs: [("Callsign", "")]);

        var result = await rig.Watcher.AnswerAsync(dialog, "ok", 1, ["4711"]);

        Assert.Equal(GsxDialogAnswerResult.Ok, result);
        Assert.NotNull(rig.Source.Answered);
        var sent = rig.Source.Answered!.Value;
        Assert.Equal(4, sent.Number);
        Assert.Equal("Enter flight details:", sent.Text);
        Assert.Equal("ok", sent.Answer);
        Assert.Equal(1, sent.Choice);
        Assert.Equal(new[] { "4711" }, sent.Values);
        Assert.Equal(new[] { "ev=dialog what=answered n=4 button=ok choice=1 result=ok" }, rig.Log);
        Assert.DoesNotContain(rig.Log, line => line.Contains("4711"));
    }

    [Fact]
    public async Task A_progress_answer_skips_the_text_check()
    {
        // A progress bar's message changes while it runs; its Cancel must not be refused for that.
        var rig = new Rig();
        var dialog = GsxDialogSample.Dialog(7, "Boarding", "Loading passengers...", buttons: [("cancel", "Cancel")], percent: 40);

        await rig.Watcher.AnswerAsync(dialog, "cancel", null, []);

        Assert.Null(rig.Source.Answered!.Value.Text);
        Assert.Equal(7, rig.Source.Answered!.Value.Number);
    }

    [Theory]
    [InlineData(GsxDialogAnswerResult.Changed, "changed")]
    [InlineData(GsxDialogAnswerResult.Gone, "gone")]
    [InlineData(GsxDialogAnswerResult.Failed, "failed")]
    public async Task A_refused_answer_is_reported_and_logged(GsxDialogAnswerResult refused, string word)
    {
        var rig = new Rig();
        rig.Source.AnswerResult = refused;

        var result = await rig.Watcher.AnswerAsync(GsxDialogSample.Dialog(2, "T", "Go?"), "ok", null, []);

        Assert.Equal(refused, result);
        Assert.Equal(new[] { "ev=dialog what=answered n=2 button=ok choice=(none) result=" + word }, rig.Log);
        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task A_source_that_throws_on_answer_reports_Failed()
    {
        var rig = new Rig();
        rig.Source.Throw = true;

        var result = await rig.Watcher.AnswerAsync(GsxDialogSample.Dialog(2, "T", "Go?"), "ok", null, []);

        Assert.Equal(GsxDialogAnswerResult.Failed, result);
        Assert.Equal(new[] { "ev=dialog what=answered n=2 button=ok choice=(none) result=failed" }, rig.Log);
    }

    [Fact]
    public async Task An_answer_the_sim_never_replies_to_is_unknown_and_called_off()
    {
        // A simulator that stalls mid-answer must not hold the pilot's window for good: after
        // the timeout the wait ends and the work still in flight is told to stop. Whether GSX's
        // page took the answer is not known then, so it is never called failed, and the page
        // gets its settle time as after an answer it took (GDLG-9, GDLG-11).
        var rig = new Rig();
        rig.Source.AnswerNeverReturns = true;
        rig.Watcher.AnswerTimeoutMs = 50;

        var result = await rig.Watcher.AnswerAsync(GsxDialogSample.Dialog(2, "T", "Go?"), "ok", null, [])
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(GsxDialogAnswerResult.Unknown, result);
        Assert.True(rig.Source.AnswerToken.IsCancellationRequested);
        Assert.Equal(new[] { "ev=dialog what=answered n=2 button=ok choice=(none) result=unknown" }, rig.Log);
        Assert.Equal(GsxDialogWatcher.AnswerSettleMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task An_answer_with_no_reply_is_settled_by_the_next_read_that_works()
    {
        // The dialog still showing seconds later: GSX has not acted, and the pilot hears it once.
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        rig.Source.AnswerResult = GsxDialogAnswerResult.Unknown;
        Assert.Equal(GsxDialogAnswerResult.Unknown, await rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []));

        rig.Now += GsxDialogWatcher.AnswerNotTakenMs;
        await rig.Poll();
        await rig.Poll();

        Assert.Single(rig.NotTaken);
        Assert.Equal(1, rig.NotTaken[0].Number);
    }

    [Fact]
    public async Task An_answer_with_no_reply_that_GSX_took_says_nothing()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        rig.Source.AnswerResult = GsxDialogAnswerResult.Unknown;
        await rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []);

        rig.Now += GsxDialogWatcher.AnswerNotTakenMs + 5000;
        rig.Source.Page = false;
        await rig.Poll();

        Assert.Empty(rig.NotTaken);
        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
    }

    [Fact]
    public async Task After_an_accepted_answer_the_page_is_left_alone_until_it_has_settled()
    {
        // Measured 2026-12-09: GSX tears its dialog page down 0.2 to 0.4 s after an answer, and
        // a read started in that time hung until its timeout, 8 times of 8 (GDLG-9).
        var rig = new Rig();
        await rig.OpenAndAnswer();
        int callsBefore = rig.Source.Calls.Length;

        Assert.Equal(GsxDialogWatcher.AnswerSettleMs, rig.Watcher.NextDelayMs());
        await rig.Poll();
        rig.Now += GsxDialogWatcher.AnswerSettleMs - 1;
        Assert.Equal(1, rig.Watcher.NextDelayMs());
        await rig.Poll();
        Assert.Equal(callsBefore, rig.Source.Calls.Length);

        rig.Now += 1;
        rig.Source.Page = false;
        await rig.Poll();

        Assert.Equal(callsBefore + 1, rig.Source.Calls.Length);
        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
    }

    [Fact]
    public async Task Once_the_page_has_settled_the_polls_come_fast_until_the_dialog_changes()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());

        await rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []);
        rig.Now += GsxDialogWatcher.AnswerSettleMs;
        Assert.Equal(GsxDialogWatcher.FastPollMs, rig.Watcher.NextDelayMs());
        await rig.Poll();
        Assert.Equal(GsxDialogWatcher.FastPollMs, rig.Watcher.NextDelayMs());

        rig.Source.Page = false;
        await rig.Poll();
        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task The_fast_polls_end_with_their_window()
    {
        var rig = new Rig();
        await rig.OpenAndAnswer();

        rig.Now += GsxDialogWatcher.FastPollWindowMs;

        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task A_poll_an_answer_overlapped_is_dropped()
    {
        // Measured 2026-12-09: right after an answer the OLD page already carries the next
        // dialog's number, and is gone 0.2 s later. What a read of that moment returns is not
        // acted on; the poll after the settle time reads the page that stays.
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.Source.HeldRead = new TaskCompletionSource<string>();
        Task pollInFlight = rig.Poll();
        await rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []);
        rig.Source.HeldRead.SetResult(GsxDialogSample.Json(2, "Next", "Second question?"));
        await pollInFlight;

        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        Assert.Equal(1, rig.Watcher.Current!.Number);

        rig.Source.HeldRead = null;
        rig.Source.ReadJson = GsxDialogSample.Json(2, "Next", "Second question?");
        rig.Now += GsxDialogWatcher.AnswerSettleMs;
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Replaced }, rig.Changes);
    }

    [Fact]
    public async Task No_poll_starts_while_an_answer_is_on_its_way()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        int callsBefore = rig.Source.Calls.Length;

        rig.Source.HeldAnswer = new TaskCompletionSource<GsxDialogAnswerResult>();
        Task<GsxDialogAnswerResult> answer = rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []);
        await rig.Poll();
        Assert.Equal(callsBefore + 1, rig.Source.Calls.Length);
        Assert.Equal("answer", rig.Source.Calls[^1]);

        rig.Source.HeldAnswer.SetResult(GsxDialogAnswerResult.Changed);
        await answer;
        await rig.Poll();

        // A refused answer changed nothing on the page: the poll goes on at once.
        Assert.Equal(new[] { "page", "read" }, rig.Source.Calls[^2..]);
    }

    [Fact]
    public async Task A_bad_read_never_polls_fast()
    {
        // Three bad reads make a dialog "unreadable"; they must span seconds, not 750 ms.
        var rig = new Rig();
        await rig.OpenAndAnswer();
        rig.Now += GsxDialogWatcher.AnswerSettleMs;

        rig.Source.ReadJson = "";
        await rig.Poll();

        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task A_listed_page_without_a_dialog_is_polled_fast_while_it_is_held()
    {
        // Between two dialogs the next one is there a fraction of a second later (GDLG-10).
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.Source.ReadJson = "{\"present\":false}";
        for (int i = 1; i < GsxDialogTracker.EmptyReadsBeforeClosed; i++)
        {
            await rig.Poll();
            Assert.Equal(GsxDialogWatcher.FastPollMs, rig.Watcher.NextDelayMs());
        }
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);

        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());
    }

    [Fact]
    public async Task An_accepted_answer_GSX_does_not_act_on_is_reported_once_on_evidence()
    {
        // The page took the answer and GSX still shows the same dialog seconds later: the pilot
        // has to hear that, or they wait on a service that will not start (GDLG-11).
        var rig = new Rig();
        await rig.OpenAndAnswer();

        rig.Now += GsxDialogWatcher.AnswerNotTakenMs - 1;
        await rig.Poll();
        Assert.Empty(rig.NotTaken);

        rig.Now += 1;
        await rig.Poll();
        await rig.Poll();

        Assert.Single(rig.NotTaken);
        Assert.Equal(1, rig.NotTaken[0].Number);
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        Assert.Equal("ev=dialog what=not-taken n=1", rig.Log[^1]);
        Assert.Single(rig.Log, line => line.Contains("what=not-taken"));
    }

    [Fact]
    public async Task A_read_that_fails_is_no_evidence_that_an_answer_was_not_taken()
    {
        // Measured 2026-12-09: the read after an answer can hang while GSX takes its page down.
        // Saying "Could not answer the GSX dialog." over that was false: the answer had worked.
        var rig = new Rig();
        await rig.OpenAndAnswer();

        rig.Now += GsxDialogWatcher.AnswerNotTakenMs + 5000;
        rig.Source.ReadJson = "";
        await rig.Poll();
        rig.Source.Page = null;
        await rig.Poll();
        rig.Source.Page = false;
        await rig.Poll();

        Assert.Empty(rig.NotTaken);
        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Closed }, rig.Changes);
    }

    [Fact]
    public async Task An_answer_GSX_acted_on_is_never_reported_as_not_taken()
    {
        var rig = new Rig();
        await rig.OpenAndAnswer();

        // The next dialog is not the one that was answered, however long it stays.
        rig.Now += GsxDialogWatcher.AnswerSettleMs;
        rig.Source.ReadJson = GsxDialogSample.Json(2, "Next", "Second question?");
        await rig.Poll();
        rig.Now += GsxDialogWatcher.AnswerNotTakenMs + 5000;
        await rig.Poll();

        Assert.Empty(rig.NotTaken);
        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Replaced }, rig.Changes);
    }

    [Fact]
    public async Task A_refused_answer_is_not_followed_up()
    {
        // The window has already said why: nothing was sent, so there is nothing to wait for.
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        rig.Source.AnswerResult = GsxDialogAnswerResult.Failed;
        await rig.Watcher.AnswerAsync(rig.Watcher.Current!, "ok", 0, []);

        rig.Now += GsxDialogWatcher.AnswerNotTakenMs + 5000;
        await rig.Poll();

        Assert.Empty(rig.NotTaken);
    }

    [Fact]
    public async Task Stop_forgets_an_answer_and_its_settle_time()
    {
        var rig = new Rig();
        await rig.OpenAndAnswer();

        rig.Watcher.Stop();
        Assert.Equal(GsxDialogWatcher.PollMs, rig.Watcher.NextDelayMs());

        // A new session, the same dialog number: nothing of the old answer is left to report.
        rig.Now += GsxDialogWatcher.AnswerNotTakenMs + 5000;
        await rig.Poll();
        await rig.Poll();

        Assert.Empty(rig.NotTaken);
        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Opened }, rig.Changes);
    }

    [Fact]
    public async Task An_unreadable_dialog_is_reported_once_with_its_text()
    {
        var rig = new Rig();
        rig.Source.ReadJson = UnreadableJson;

        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable + 2; i++) await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Unreadable }, rig.Changes);
        Assert.Null(rig.Events[0].Dialog);
        Assert.Equal("Odd layout", rig.Events[0].Plain);
        Assert.Equal(new[] { "ev=dialog what=unreadable text=\"Odd layout\" html=\"<p>Odd layout</p>\"" }, rig.Log);

        rig.Source.Page = false;
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Unreadable, GsxDialogChange.Closed }, rig.Changes);
        Assert.Null(rig.Events[1].Dialog);
        // Nothing with a number closed, so there is no closed line to write.
        Assert.Single(rig.Log);
    }

    [Fact]
    public async Task Stop_forgets_the_dialog_without_an_event()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();

        rig.Watcher.Stop();

        Assert.Null(rig.Watcher.Current);
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
        rig.Source.Page = false;
        await rig.Poll();
        Assert.Equal(new[] { GsxDialogChange.Opened }, rig.Changes);
    }

    [Fact]
    public async Task An_event_still_on_its_way_when_the_watcher_stops_is_dropped()
    {
        // The window must not open for an aircraft session that has already ended.
        var rig = new Rig { RunPostedInline = false };
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        Assert.Single(rig.Posted);

        rig.Watcher.Stop();
        foreach (var action in rig.Posted) action();

        Assert.Empty(rig.Events);
    }

    [Fact]
    public async Task Percent_ticks_are_events_but_not_log_lines()
    {
        var rig = new Rig();
        rig.Source.ReadJson = GsxDialogTests.ProgressJson("10");
        await rig.Poll();
        rig.Source.ReadJson = GsxDialogTests.ProgressJson("20");
        await rig.Poll();
        rig.Source.ReadJson = GsxDialogTests.ProgressJson("20", text: "Phase two");
        await rig.Poll();

        Assert.Equal(
            new[] { GsxDialogChange.Opened, GsxDialogChange.ProgressTick, GsxDialogChange.ProgressChanged },
            rig.Changes);
        Assert.Equal(20, rig.Events[1].Dialog!.ProgressPercent);
        Assert.Equal("Phase two", rig.Events[2].Dialog!.Text);
        Assert.Single(rig.Log);
        Assert.StartsWith("ev=dialog what=opened kind=progress n=7 ", rig.Log[0]);
    }

    [Fact]
    public async Task A_replaced_dialog_is_logged_as_opened()
    {
        var rig = new Rig();
        rig.Source.ReadJson = Choice;
        await rig.Poll();
        rig.Source.ReadJson = GsxDialogSample.Json(2, "Next", "Second question?");
        await rig.Poll();

        Assert.Equal(new[] { GsxDialogChange.Opened, GsxDialogChange.Replaced }, rig.Changes);
        Assert.Equal(2, rig.Log.Count);
        Assert.StartsWith("ev=dialog what=opened kind=blocking n=2 ", rig.Log[1]);
    }
}
