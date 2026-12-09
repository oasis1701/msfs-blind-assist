namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>What the answer window does once an answer's result is in.</summary>
public enum GsxDialogAnswerFollowUp
{
    /// <summary>The window holds another dialog by now, or none: the watcher speaks for it.</summary>
    Nothing,
    /// <summary>GSX's page took the answer, or may have: say nothing and keep the buttons locked until the watcher's verdict.</summary>
    AwaitVerdict,
    /// <summary>GSX no longer shows this dialog: say so.</summary>
    SayGone,
    /// <summary>The answer did not reach GSX: say so.</summary>
    SayFailed,
}

/// <summary>
/// Which button press <c>GsxDialogForm</c> takes, and what it does with an answer's result. One
/// answer at a time: a press while one is on its way, or while GSX has not yet been seen to act
/// on one its page took, is not taken, so no dialog is answered twice.
///
/// <para>
/// The lock belongs to the DIALOG the window holds, not to the window being on screen. Putting
/// the window away or bringing it back with the same dialog changes nothing here: the answer on
/// its way stays locked, and its failure is still said. Only <see cref="DialogChanged"/> (the
/// window holds another dialog, or none) frees the buttons and drops a result still to come.
/// </para>
///
/// <para>Not thread-safe: the window calls it on the UI thread.</para>
/// </summary>
public sealed class GsxDialogAnswerLock
{
    /// <summary>
    /// How long the buttons stay locked after an answer GSX's page took when the watcher gives
    /// no verdict. With reads that work, the verdict comes within
    /// <see cref="GsxDialogWatcher.AnswerNotTakenMs"/> plus one poll and its read, about five
    /// and a half seconds; this is clearly after that, so a second press never overtakes it.
    /// With reads that keep failing there is no verdict, and the window must not stay locked.
    /// </summary>
    public const int UnlockWithoutVerdictMs = 8000;

    private enum Phase { Free, Sending, AwaitingVerdict }

    private Phase _phase;
    // Names one answer. Bumped by every press that is taken and whenever the dialog changes, so
    // a result or a release that comes late finds another number and does nothing.
    private int _ticket;

    /// <summary>True while a press is not taken.</summary>
    public bool Locked => _phase != Phase.Free;

    /// <summary>
    /// A button was pressed. False when the press is not taken; else the answer goes out under
    /// <paramref name="ticket"/>.
    /// </summary>
    public bool TryBegin(out int ticket)
    {
        ticket = 0;
        if (_phase != Phase.Free) return false;
        _phase = Phase.Sending;
        ticket = ++_ticket;
        return true;
    }

    /// <summary>The answer sent under <paramref name="ticket"/> came back with <paramref name="result"/>.</summary>
    public GsxDialogAnswerFollowUp Complete(int ticket, GsxDialogAnswerResult result)
    {
        if (ticket != _ticket || _phase != Phase.Sending) return GsxDialogAnswerFollowUp.Nothing;
        switch (result)
        {
            case GsxDialogAnswerResult.Ok:
            case GsxDialogAnswerResult.Unknown:
                // Whether GSX acted on it is the watcher's to say, on a read of the page (GDLG-11).
                _phase = Phase.AwaitingVerdict;
                return GsxDialogAnswerFollowUp.AwaitVerdict;
            case GsxDialogAnswerResult.Gone:
            case GsxDialogAnswerResult.Changed:
                _phase = Phase.Free;
                return GsxDialogAnswerFollowUp.SayGone;
            default:
                _phase = Phase.Free;
                return GsxDialogAnswerFollowUp.SayFailed;
        }
    }

    /// <summary>
    /// The watcher saw that GSX has not acted on the answer its page took: the buttons take a
    /// press again. An answer still on its way stays locked; the verdict is about an earlier one.
    /// </summary>
    public void VerdictArrived()
    {
        if (_phase == Phase.AwaitingVerdict) _phase = Phase.Free;
    }

    /// <summary>
    /// Frees the buttons if the answer sent under <paramref name="ticket"/> still holds them:
    /// no verdict came in <see cref="UnlockWithoutVerdictMs"/>, or handling its result failed.
    /// </summary>
    public void Release(int ticket)
    {
        if (ticket == _ticket) _phase = Phase.Free;
    }

    /// <summary>The window holds another dialog now, or none.</summary>
    public void DialogChanged()
    {
        _ticket++;
        _phase = Phase.Free;
    }
}
