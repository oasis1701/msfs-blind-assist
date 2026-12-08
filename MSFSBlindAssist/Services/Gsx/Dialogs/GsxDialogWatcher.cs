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

    /// <summary>The poll after an accepted answer, so the window closes as soon as GSX took it.</summary>
    public const int FastPollMs = 250;

    /// <summary>How long the fast poll lasts when the dialog does not change.</summary>
    public const int FastPollWindowMs = 3000;

    /// <summary>
    /// How long an answer may take before it counts as failed. A healthy sim takes one well
    /// under a second; this leaves room for a sim that hitches for a few seconds.
    /// </summary>
    internal int AnswerTimeoutMs { get; set; } = 8000;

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

    /// <summary>The readable dialog now open, else null. Safe from any thread.</summary>
    public GsxDialog? Current
    {
        get { lock (_gate) return _tracker.Current; }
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
        }
        Interlocked.Exchange(ref _fastUntilTick, 0);
        _lastReadBad = false;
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
        GsxDialogAnswerResult result;
        // A sim that stalls mid-answer must not leave the pilot with a window that says nothing
        // and takes no second press: the token calls the work in flight off, and WaitAsync ends
        // the wait even if that work does not listen.
        using var timeout = new CancellationTokenSource(AnswerTimeoutMs);
        try
        {
            string? text = dialog.Kind == GsxDialogKind.Blocking ? dialog.Text : null;
            result = await _source.AnswerAsync(dialog.Number, text, answer, choice, values, timeout.Token)
                .WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            Log.Debug(LogCategory, $"Answer timed out after {AnswerTimeoutMs} ms");
            result = GsxDialogAnswerResult.Failed;
        }
        catch (Exception ex)
        {
            Log.Debug(LogCategory, $"Answer failed: {ex.Message}");
            result = GsxDialogAnswerResult.Failed;
        }

        // The button and the chosen row, never a typed value (GDLG-8).
        _log(GsxDialogLog.FormatAnswered(dialog.Number, answer, choice, ResultWord(result)));

        if (result == GsxDialogAnswerResult.Ok)
        {
            Interlocked.Exchange(ref _fastUntilTick, Environment.TickCount64 + FastPollWindowMs);
            Wake();
        }
        return result;
    }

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
        lock (_gate) dialogOnRecord = _tracker.HasDialog;

        if (dialogOnRecord || _gsxAvailable())
        {
            pagePresent = await _source.IsDialogPagePresentAsync(ct).ConfigureAwait(false);
            if (pagePresent == true) read = GsxDialog.Parse(await _source.ReadAsync(ct).ConfigureAwait(false));
        }

        GsxDialogChange change;
        GsxDialog? previous, current;
        string plain, html;
        lock (_gate)
        {
            // Stopped while this poll was in flight: its answer belongs to a session that ended.
            if (generation != _generation) return;
            previous = _tracker.Current;
            change = _tracker.Observe(pagePresent, read);
            current = _tracker.Current;
            plain = _tracker.UnreadablePlainText;
            html = _tracker.UnreadableHtml;
        }

        // Never fast after a bad read: three of them call a dialog unreadable, and they must
        // span seconds, not three quarters of one.
        _lastReadBad = pagePresent == true && read is not { State: GsxDialogState.Readable or GsxDialogState.NoDialog };

        GsxDialog? reported;
        switch (change)
        {
            case GsxDialogChange.None:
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
                _log(GsxDialogLog.FormatUnreadable(plain, html));
                reported = null;
                break;
            default:
                // ProgressChanged, ProgressTick: events, never log lines (GSX-8).
                reported = current;
                break;
        }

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
        if (_lastReadBad) return PollMs;
        return Environment.TickCount64 < Interlocked.Read(ref _fastUntilTick) ? FastPollMs : PollMs;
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
                // Returns early when an answer was just accepted (Wake).
                await _wake.WaitAsync(NextDelayMs(), ct).ConfigureAwait(false);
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
        _ => "failed",
    };
}
