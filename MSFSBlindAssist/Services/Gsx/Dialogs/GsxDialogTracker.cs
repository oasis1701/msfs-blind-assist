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
    /// Bad reads in a row before a dialog is called unreadable: one slow frame, or the moment
    /// GSX rebuilds its layout, must say nothing.
    /// </summary>
    public const int BadReadsBeforeUnreadable = 3;

    private int _badReads;
    private bool _unreadableReported;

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
    /// nothing (GDLG-7): the answer window must not close and reopen over one missed poll.
    /// </summary>
    public GsxDialogChange Observe(bool? pagePresent, GsxDialog? read)
    {
        if (pagePresent is null) return GsxDialogChange.None;

        if (pagePresent == false || read is { State: GsxDialogState.NoDialog })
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
            UnreadablePlainText = read!.PlainText;
            UnreadableHtml = read.Html;
        }
        // With a dialog on record, a FAILED read says nothing about what GSX shows, so it neither
        // counts nor clears the count; only a layout positively seen and not understood does.
        if (Current is not null && !unreadable) return GsxDialogChange.None;
        if (_unreadableReported) return GsxDialogChange.None;
        if (++_badReads < BadReadsBeforeUnreadable) return GsxDialogChange.None;

        Current = null;
        _unreadableReported = true;
        return GsxDialogChange.Unreadable;
    }

    /// <summary>Forgets everything and reports nothing (GSX stopped, the aircraft changed).</summary>
    public void Reset()
    {
        Current = null;
        _badReads = 0;
        _unreadableReported = false;
        UnreadablePlainText = "";
        UnreadableHtml = "";
    }
}
