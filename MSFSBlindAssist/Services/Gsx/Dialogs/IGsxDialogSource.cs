namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>What became of an answer sent to GSX's dialog page.</summary>
public enum GsxDialogAnswerResult
{
    /// <summary>The page took the answer. Whether GSX acted on it shows when the dialog closes.</summary>
    Ok,
    /// <summary>GSX shows no dialog any more.</summary>
    Gone,
    /// <summary>GSX shows another dialog than the one answered; nothing was sent (GDLG-3).</summary>
    Changed,
    /// <summary>The answer could not be delivered (no connection, no such button, a script error).</summary>
    Failed,
    /// <summary>
    /// The answer went out and no reply came back, or the wait for it ran out: GSX's page may or
    /// may not have taken it. Never reported as failed; the next read of the page that works
    /// says what became of it (GDLG-11).
    /// </summary>
    Unknown,
}

/// <summary>
/// Where <see cref="GsxDialogWatcher"/> gets GSX's dialog from and sends its answer to. The one
/// real implementation talks to the sim's debugger (<c>CoherentGsxDialogClient</c>); the seam
/// exists so the watcher's loop can be tested without a simulator, and so that only this source
/// changes if GSX one day publishes its dialogs on the Remote API.
/// </summary>
public interface IGsxDialogSource
{
    /// <summary>True when the sim lists GSX's dialog page, false when it does not, null when that cannot be told.</summary>
    Task<bool?> IsDialogPagePresentAsync(CancellationToken ct);

    /// <summary>The reader script's JSON for <see cref="GsxDialog.Parse"/>; "" when the read failed.</summary>
    Task<string> ReadAsync(CancellationToken ct);

    /// <param name="number">The dialog's number as read; the page refuses another.</param>
    /// <param name="text">The dialog's message as read, or null to skip that check (a progress bar's message changes).</param>
    /// <param name="answer">GSX's answer name of the button.</param>
    /// <param name="choice">GSX's index of the chosen row, or null to leave the page's choice alone.</param>
    /// <param name="values">The text fields' values, in the fields' order.</param>
    Task<GsxDialogAnswerResult> AnswerAsync(int number, string? text, string answer, int? choice, IReadOnlyList<string> values, CancellationToken ct);
}
