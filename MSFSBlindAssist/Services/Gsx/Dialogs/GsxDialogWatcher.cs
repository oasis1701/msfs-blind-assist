using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>
/// Watches for the dialogs GSX shows for an airport or aircraft profile and forwards the pilot's
/// answer. One background loop asks the source once a second whether GSX's dialog page is there,
/// reads it while it is, and feeds <see cref="GsxDialogTracker"/>; what the tracker makes of it
/// is posted to the UI thread as <see cref="DialogChanged"/>.
///
/// <para>
/// Nothing here answers anything by itself (GDLG-4): <see cref="AnswerAsync"/> is called from
/// the pilot's own button press, for the dialog that press was made on.
/// </para>
/// </summary>
public sealed class GsxDialogWatcher : IDisposable
{
    /// <summary>The steady poll, dialog or not.</summary>
    public const int PollMs = 1000;

    /// <summary>
    /// The poll once the page has settled after an accepted answer, and while the next dialog's
    /// page is loading: the window then follows GSX within a quarter of a second.
    /// </summary>
    public const int FastPollMs = 250;

    /// <summary>How long after an accepted answer the fast poll lasts when the dialog does not change.</summary>
    public const int FastPollWindowMs = 3000;

    /// <summary>
    /// How long the wait for an answer's reply lasts. A healthy sim takes well under a second;
    /// this leaves room for a sim that hitches for a few seconds. An answer cut short here is
    /// <see cref="GsxDialogAnswerResult.Unknown"/>, never failed: GSX's page may have taken it.
    /// </summary>
    internal int AnswerTimeoutMs { get; set; } = 8000;

    /// <summary>
    /// How long GSX's page is left alone after it took an answer (GDLG-9). Measured 2026-12-09:
    /// GSX takes the page down 0.2 to 0.4 s after an answer, and a read started then hung until
    /// its timeout (8 of 8). 0.4 s after the answer the page is gone, or the next dialog's page
    /// is listed and has its dialog by 0.6 s.
    /// </summary>
    public const int AnswerSettleMs = 800;

    /// <summary>
    /// A successful read begun this long after an accepted answer that still shows the answered
    /// dialog means GSX did not act on it (GDLG-11).
    /// </summary>
    public const int AnswerNotTakenMs = 3000;

    /// <summary>Milliseconds that only go up. Replaced in tests.</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    private const string LogCategory = "GsxDialog";

    private readonly IGsxDialogSource _source;
    private readonly Func<bool> _gsxAvailable;
    private readonly Action<Action> _postToUi;
    private readonly Action<string> _log;

    private readonly object _gate = new();
    private readonly GsxDialogTracker _tracker = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private CancellationTokenSource? _cts;

    // Bumped by Stop: an event posted before it and delivered after it is dropped.
    private volatile int _generation;
    private long _fastUntilTick;
    private volatile bool _lastReadBad;
    private volatile bool _holdingEmptyPage;

    // All under _gate. GDLG-9: no poll starts while an answer is on its way or the page settles
    // after one, and a poll an answer overlapped is dropped (_answerEpoch moved under it).
    private int _answersInFlight;
    private int _answerEpoch;
    private long _settleUntilTick;
    // GDLG-11: the answer GSX's page took, or may have taken, that GSX has not yet been seen to
    // act on.
    private (int Number, long AcceptedTick)? _awaitingEffect;
    // GDLG-12: the dialog whose cursor-off line is written; the reader repeats the flag on
    // every read of that dialog.
    private int? _cursorOffLoggedFor;

    /// <param name="source">Where the dialog is read from and answered.</param>
    /// <param name="gsxAvailable">False while GSX is not running: then nobody looks for a new dialog. One already reported is followed until the sim stops listing its page.</param>
    /// <param name="postToUi">Runs an action on the UI thread; must not throw when the UI is going away (A380C-6).</param>
    /// <param name="log">The gsx.log sink; <see cref="GsxDialogLog.Write"/> when null.</param>
    public GsxDialogWatcher(IGsxDialogSource source, Func<bool> gsxAvailable, Action<Action> postToUi, Action<string>? log = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _gsxAvailable = gsxAvailable ?? throw new ArgumentNullException(nameof(gsxAvailable));
        _postToUi = postToUi ?? throw new ArgumentNullException(nameof(postToUi));
        _log = log ?? GsxDialogLog.Write;
    }

    /// <summary>
    /// (what changed, the dialog, an unreadable dialog's text). The dialog is the one now showing
    /// for Opened, Replaced, ProgressChanged and ProgressTick, the one that was showing for
    /// Closed (null when what closed was an unreadable one), and null for Unreadable. Raised
    /// through <c>postToUi</c>.
    /// </summary>
    public event Action<GsxDialogChange, GsxDialog?, string>? DialogChanged;

    /// <summary>
    /// GSX's page took the pilot's answer, and a read made <see cref="AnswerNotTakenMs"/> or more
    /// later still shows that dialog. Raised once per accepted answer, through <c>postToUi</c>,
    /// and only on such a read: one that failed is no evidence either way (GDLG-11).
    /// </summary>
    public event Action<GsxDialog>? AnswerNotTaken;

    /// <summary>The readable dialog now open, else null. Safe from any thread.</summary>
    public GsxDialog? Current
    {
        get { lock (_gate) return _tracker.Current; }
    }

    /// <summary>
    /// True from the moment a dialog was reported as unreadable until GSX stops showing it: GSX
    /// waits, and nothing here can answer. Safe from any thread.
    /// </summary>
    public bool UnreadableShowing
    {
        get { lock (_gate) return _tracker.UnreadableReported; }
    }

    /// <summary>Starts the loop. Does nothing when it already runs.</summary>
    public void Start()
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_cts is not null) return;
            _cts = new CancellationTokenSource();
            token = _cts.Token;
        }
        _ = Task.Run(() => RunAsync(token));
    }

    /// <summary>
    /// Stops the loop and forgets the dialog. Raises nothing: whoever stops the watcher also
    /// closes the window it opened.
    /// </summary>
    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
            _generation++;
            _tracker.Reset();
            // Not _answersInFlight: an answer still on its way counts itself down.
            _settleUntilTick = 0;
            _awaitingEffect = null;
            _cursorOffLoggedFor = null;
        }
        Interlocked.Exchange(ref _fastUntilTick, 0);
        _lastReadBad = false;
        _holdingEmptyPage = false;
        if (cts is null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose() => Stop();

    /// <summary>
    /// Sends the pilot's answer for <paramref name="dialog"/>. The page re-checks that it still
    /// shows that dialog (its number, and for a blocking dialog its message) and refuses
    /// otherwise (GDLG-3). A progress bar's message changes while it runs, so its Cancel is
    /// checked by number alone.
    /// </summary>
    public async Task<GsxDialogAnswerResult> AnswerAsync(GsxDialog dialog, string answer, int? choice, IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        GsxDialogAnswerResult result = GsxDialogAnswerResult.Failed;
        int generation;
        lock (_gate)
        {
            generation = _generation;
            _answersInFlight++;
            _answerEpoch++;
        }
        // A sim that stalls mid-answer must not hold the pilot's window for good: the token calls
        // the work in flight off, and WaitAsync ends the wait even if that work does not listen.
        using var timeout = new CancellationTokenSource(AnswerTimeoutMs);
        try
        {
            string? text = dialog.Kind == GsxDialogKind.Blocking ? dialog.Text : null;
            result = await _source.AnswerAsync(dialog.Number, text, answer, choice, values, timeout.Token)
                .WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            // Cut short: GSX's page may have taken it. The next read that works says (GDLG-11).
            Log.Debug(LogCategory, $"Answer timed out after {AnswerTimeoutMs} ms");
            result = GsxDialogAnswerResult.Unknown;
        }
        catch (Exception ex)
        {
            Log.Debug(LogCategory, $"Answer failed: {ex.Message}");
            result = GsxDialogAnswerResult.Failed;
        }
        finally
        {
            lock (_gate)
            {
                _answersInFlight--;
                // Not for a session that ended while the answer was on its way.
                if (MayHaveReachedGsx(result) && generation == _generation)
                {
                    long now = Clock();
                    _settleUntilTick = now + AnswerSettleMs;
                    _awaitingEffect = (dialog.Number, now);
                    Interlocked.Exchange(ref _fastUntilTick, now + FastPollWindowMs);
                }
            }
        }

        // The button and the chosen row, never a typed value (GDLG-8).
        _log(GsxDialogLog.FormatAnswered(dialog.Number, answer, choice, ResultWord(result)));

        // The loop's wait starts over: with the settle time after an answer the page took.
        if (MayHaveReachedGsx(result)) Wake();
        return result;
    }

    // An answer with no reply is treated as one the page took: GSX may be taking its page down
    // (GDLG-9), and whether it acted shows on the next read that works (GDLG-11).
    private static bool MayHaveReachedGsx(GsxDialogAnswerResult result) =>
        result is GsxDialogAnswerResult.Ok or GsxDialogAnswerResult.Unknown;

    /// <summary>One poll: ask, read, track, log, post. Exceptions from the source pass through to the loop.</summary>
    internal async Task PollOnceAsync(CancellationToken ct)
    {
        int generation = _generation;
        bool? pagePresent = false;
        GsxDialog? read = null;

        // "GSX is not there" only keeps the watcher from LOOKING for a dialog. Once the pilot
        // has been told of one, the sim's page list alone says when it is gone: GSX's connection
        // can drop for a second and come back with the dialog still on screen, and closing the
        // answer window over that would throw away what the pilot typed.
        bool dialogOnRecord;
        int answerEpoch;
        long startedTick = Clock();
        lock (_gate)
        {
            // GDLG-9: GSX takes its page down right after an answer; a read of that moment hangs.
            if (_answersInFlight > 0 || startedTick < _settleUntilTick) return;
            answerEpoch = _answerEpoch;
            dialogOnRecord = _tracker.HasDialog;
        }

        if (dialogOnRecord || _gsxAvailable())
        {
            pagePresent = await _source.IsDialogPagePresentAsync(ct).ConfigureAwait(false);
            if (pagePresent == true) read = GsxDialog.Parse(await _source.ReadAsync(ct).ConfigureAwait(false));
        }

        GsxDialogChange change;
        GsxDialog? previous, current, notTaken = null;
        string plain, html;
        string? cursorOffLine = null;
        lock (_gate)
        {
            // Stopped while this poll was in flight: its answer belongs to a session that ended.
            if (generation != _generation) return;
            // An answer went out while this poll was under way: it read the page GSX was about
            // to take down, which can already carry the next dialog's number (GDLG-9).
            if (answerEpoch != _answerEpoch || _answersInFlight > 0) return;
            previous = _tracker.Current;
            change = _tracker.Observe(pagePresent, read);
            current = _tracker.Current;
            plain = _tracker.UnreadablePlainText;
            html = _tracker.UnreadableHtml;
            _holdingEmptyPage = _tracker.HoldingEmptyPage;

            // GDLG-11: only a read that worked says whether GSX acted on the answer.
            if (_awaitingEffect is { } awaited)
            {
                bool movedOn = change is GsxDialogChange.Opened or GsxDialogChange.Replaced
                    or GsxDialogChange.Closed or GsxDialogChange.Unreadable
                    || current is null || current.Number != awaited.Number;
                if (movedOn)
                {
                    _awaitingEffect = null;
                }
                else if (read is { State: GsxDialogState.Readable } && startedTick - awaited.AcceptedTick >= AnswerNotTakenMs)
                {
                    _awaitingEffect = null;
                    notTaken = current;
                }
            }

            // GDLG-12: the reader took the cursor off GSX's own text field for this dialog. It
            // says so on every read of it, so a read that was lost cannot take the line with
            // it; the line is written once per dialog, after the dialog's "opened" line, and
            // there is nothing for the window to do.
            if (current is null)
            {
                _cursorOffLoggedFor = null;
            }
            else if (read is { State: GsxDialogState.Readable, CursorTakenOff: true }
                && _cursorOffLoggedFor != current.Number)
            {
                _cursorOffLoggedFor = current.Number;
                cursorOffLine = GsxDialogLog.FormatCursorOff(current.Number);
            }
        }

        // Never fast after a bad read: three of them call a dialog unreadable, and they must
        // span seconds, not three quarters of one.
        _lastReadBad = pagePresent == true && read is not { State: GsxDialogState.Readable or GsxDialogState.NoDialog };

        if (notTaken is not null)
        {
            _log(GsxDialogLog.FormatNotTaken(notTaken.Number));
            _postToUi(() =>
            {
                if (generation != _generation) return;
                AnswerNotTaken?.Invoke(notTaken);
            });
        }

        GsxDialog? reported;
        switch (change)
        {
            case GsxDialogChange.None:
                if (cursorOffLine is not null) _log(cursorOffLine);
                return;
            case GsxDialogChange.Opened:
            case GsxDialogChange.Replaced:
                _log(GsxDialogLog.FormatOpened(current!));
                reported = current;
                break;
            case GsxDialogChange.Closed:
                // An unreadable dialog had no number to close.
                if (previous is not null) _log(GsxDialogLog.FormatClosed(previous.Number));
                reported = previous;
                break;
            case GsxDialogChange.Unreadable:
                // The readable dialog it took the place of is gone, and its window closes.
                if (previous is not null) _log(GsxDialogLog.FormatClosed(previous.Number));
                _log(GsxDialogLog.FormatUnreadable(plain, html));
                reported = null;
                break;
            default:
                // ProgressChanged, ProgressTick: events, never log lines (GSX-8).
                reported = current;
                break;
        }
        if (cursorOffLine is not null) _log(cursorOffLine);

        // The dialog changed: what the fast poll was waiting for has happened.
        if (change != GsxDialogChange.ProgressTick && change != GsxDialogChange.ProgressChanged)
            Interlocked.Exchange(ref _fastUntilTick, 0);

        string unreadableText = change == GsxDialogChange.Unreadable ? plain : "";
        _postToUi(() =>
        {
            if (generation != _generation) return;
            DialogChanged?.Invoke(change, reported, unreadableText);
        });
    }

    /// <summary>How long the loop waits before its next poll.</summary>
    internal int NextDelayMs()
    {
        long now = Clock();
        long settleLeft;
        lock (_gate) settleLeft = _settleUntilTick - now;
        // GDLG-9: the rest of the settle time after an accepted answer, whatever else holds.
        if (settleLeft > 0) return (int)Math.Min(settleLeft, AnswerSettleMs);
        if (_lastReadBad) return PollMs;
        // GDLG-10: the next dialog's page is loading; it has its dialog a moment later.
        if (_holdingEmptyPage) return FastPollMs;
        return now < Interlocked.Read(ref _fastUntilTick) ? FastPollMs : PollMs;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        string? lastError = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(ct).ConfigureAwait(false);
                lastError = null;
            }
            // COH-1: only our own cancellation ends the loop. .NET also throws
            // OperationCanceledException for a send on a socket the sim dropped.
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // One line per distinct failure in a row, not one per poll.
                if (!string.Equals(ex.Message, lastError, StringComparison.Ordinal))
                {
                    lastError = ex.Message;
                    Log.Debug(LogCategory, $"Poll failed: {ex.GetType().Name}: {ex.Message}");
                }
            }

            try
            {
                // Woken when an answer was just accepted: the wait starts over, now with the
                // settle time (GDLG-9), and the poll follows when a wait runs out.
                while (await _wake.WaitAsync(NextDelayMs(), ct).ConfigureAwait(false)) { }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (OperationCanceledException) { }
        }
    }

    private void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { /* already woken */ }
    }

    private static string ResultWord(GsxDialogAnswerResult result) => result switch
    {
        GsxDialogAnswerResult.Ok => "ok",
        GsxDialogAnswerResult.Gone => "gone",
        GsxDialogAnswerResult.Changed => "changed",
        GsxDialogAnswerResult.Unknown => "unknown",
        _ => "failed",
    };
}
