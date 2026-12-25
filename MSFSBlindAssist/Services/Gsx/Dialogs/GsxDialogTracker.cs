namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>What one poll of GSX's dialog page changed.</summary>
public enum GsxDialogChange
{
    /// <summary>Nothing worth acting on.</summary>
    None,
    /// <summary>A dialog appeared where there was none.</summary>
    Opened,
    /// <summary>Another dialog took the place of the open one.</summary>
    Replaced,
    /// <summary>A progress bar's message changed.</summary>
    ProgressChanged,
    /// <summary>A progress bar's percent changed, its message did not. Never spoken.</summary>
    ProgressTick,
    /// <summary>The dialog (or the unreadable one that was reported) is gone.</summary>
    Closed,
    /// <summary>GSX shows a dialog that cannot be read. Reported once per appearance.</summary>
    Unreadable,
}

/// <summary>
/// Turns one read of GSX's dialog page per poll into the few moments worth acting on. Not
/// thread-safe: <see cref="GsxDialogWatcher"/> feeds it from one loop.
/// </summary>
public sealed class GsxDialogTracker
{
    /// <summary>
    /// Reads in a row of a layout that is not understood before a dialog is called unreadable:
    /// the moment GSX rebuilds its layout must say nothing.
    /// </summary>
    public const int BadReadsBeforeUnreadable = 3;

    /// <summary>
    /// Bad reads in a row before a dialog is called unreadable when the reads FAILED (no reply,
    /// a timeout, a script error) and no dialog is on record. A failed read is not a layout seen
    /// and not understood: a simulator that stutters while the dialog's page appears fails a few
    /// reads and then shows a dialog that reads fine, and three such reads must not announce a
    /// dialog that "cannot be read". A page whose reads never work is still announced, later:
    /// with the steady poll this many reads span eight seconds or more.
    /// </summary>
    public const int FailedReadsBeforeUnreadable = 8;

    /// <summary>
    /// Reads in a row of a LISTED page that shows no dialog before a dialog on record counts as
    /// closed (GDLG-10). Between two dialogs GSX lists the next dialog's page before that page has
    /// its dialog: 0.2 s, and 0.35 s after a progress bar (measured 2026-12-09). At the fast
    /// poll this many reads span about a second.
    /// </summary>
    public const int EmptyReadsBeforeClosed = 4;

    private int _badReads;
    private int _failedReads;
    private int _emptyReads;
    private bool _unreadableReported;

    /// <summary>
    /// True from the report of an unreadable dialog until it is gone: GSX shows something the
    /// pilot was told of once and cannot answer here.
    /// </summary>
    public bool UnreadableReported => _unreadableReported;

    /// <summary>
    /// True while a dialog on record is kept over a listed page that shows none: the next read
    /// is worth making soon.
    /// </summary>
    public bool HoldingEmptyPage => _emptyReads > 0;

    /// <summary>The readable dialog now open, else null.</summary>
    public GsxDialog? Current { get; private set; }

    /// <summary>
    /// True while the pilot has been told of a dialog that has not closed yet: a readable one, or
    /// an unreadable one that was reported. Bad reads not reported yet do not count.
    /// </summary>
    public bool HasDialog => Current is not null || _unreadableReported;

    /// <summary>The text of the unreadable layout last seen in the current run of bad reads, "" when none.</summary>
    public string UnreadablePlainText { get; private set; } = "";

    /// <summary>That layout's markup (for the log), "" when none.</summary>
    public string UnreadableHtml { get; private set; } = "";

    /// <summary>
    /// One poll. <paramref name="pagePresent"/>: true when the sim lists GSX's dialog page, false
    /// when it does not, null when that is unknown (the debugger did not answer). Unknown changes
    /// nothing (GDLG-7): the answer window must not close and reopen over one missed poll. A
    /// listed page that shows no dialog closes the one on record only after
    /// <see cref="EmptyReadsBeforeClosed"/> such reads in a row (GDLG-10).
    /// </summary>
    public GsxDialogChange Observe(bool? pagePresent, GsxDialog? read)
    {
        if (pagePresent is null) return GsxDialogChange.None;

        bool emptyPage = pagePresent == true && read is { State: GsxDialogState.NoDialog };
        // GDLG-10: the page is listed and has no dialog yet. With a dialog on record that is
        // most likely the next dialog's page still loading, so it is not "closed" at once.
        if (emptyPage && HasDialog && ++_emptyReads < EmptyReadsBeforeClosed) return GsxDialogChange.None;

        if (pagePresent == false || emptyPage)
        {
            bool hadSomething = HasDialog;
            Reset();
            return hadSomething ? GsxDialogChange.Closed : GsxDialogChange.None;
        }

        if (read is { State: GsxDialogState.Readable })
        {
            var previous = Current;
            Reset();
            Current = read;
            if (previous is null) return GsxDialogChange.Opened;
            if (previous.Number != read.Number || previous.Kind != read.Kind) return GsxDialogChange.Replaced;
            bool sameText = string.Equals(previous.Text, read.Text, StringComparison.Ordinal);
            if (read.Kind == GsxDialogKind.Blocking)
                return sameText ? GsxDialogChange.None : GsxDialogChange.Replaced;
            if (!sameText) return GsxDialogChange.ProgressChanged;
            return previous.ProgressPercent != read.ProgressPercent ? GsxDialogChange.ProgressTick : GsxDialogChange.None;
        }

        // The page is there and the read is bad: an unknown layout, or no usable answer at all.
        bool unreadable = read is { State: GsxDialogState.Unreadable };
        if (unreadable)
        {
            // Something is showing again: the run of empty reads is over.
            _emptyReads = 0;
            UnreadablePlainText = read!.PlainText;
            UnreadableHtml = read.Html;
        }
        // With a dialog on record, a FAILED read says nothing about what GSX shows, so it neither
        // counts nor clears the count; only a layout positively seen and not understood does.
        if (Current is not null && !unreadable) return GsxDialogChange.None;
        if (_unreadableReported) return GsxDialogChange.None;
        // A layout seen and not understood counts toward the short limit. A read that failed
        // counts toward the long one only (see FailedReadsBeforeUnreadable).
        if (unreadable) _badReads++;
        else _failedReads++;
        if (_badReads < BadReadsBeforeUnreadable && _badReads + _failedReads < FailedReadsBeforeUnreadable)
            return GsxDialogChange.None;

        Current = null;
        _unreadableReported = true;
        return GsxDialogChange.Unreadable;
    }

    /// <summary>Forgets everything and reports nothing (GSX stopped, the aircraft changed).</summary>
    public void Reset()
    {
        Current = null;
        _badReads = 0;
        _failedReads = 0;
        _emptyReads = 0;
        _unreadableReported = false;
        UnreadablePlainText = "";
        UnreadableHtml = "";
    }
}
