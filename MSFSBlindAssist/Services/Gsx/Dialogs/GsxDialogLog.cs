using System.Globalization;
using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>
/// The <c>ev=dialog</c> lines in gsx.log: one when a handler dialog opens, one when it is
/// answered, one when GSX's page took an answer and still shows the dialog, one when the
/// cursor was taken off GSX's own text field, one when it closes, one when it cannot be read. Same shape as the rest of the
/// file (GSX-12: bare tokens or <see cref="GsxDiagnosticLog.Quote"/>d values, one line).
///
/// <para>
/// Never here (GDLG-8): a typed text-field VALUE (an opened line carries the fields' LABELS; a
/// default can be the pilot's own earlier entry), a line per poll or per percent tick (GSX-8),
/// and any claim that a dialog was spoken (GSX-10): "opened" means GSX showed it.
/// </para>
/// </summary>
public static class GsxDialogLog
{
    /// <summary>A dialog's message is a screenful at most; this only stops a runaway script.</summary>
    internal const int MaxTextChars = 2000;

    /// <summary>The reader script already caps an unreadable layout's markup at this length.</summary>
    internal const int MaxHtmlChars = 4000;

    private const string ListSeparator = " | ";

    public static string FormatOpened(GsxDialog d)
    {
        string choices = string.Join(ListSeparator, d.Choices.Select(c =>
            Number(c.Index) + ": " + c.Text + (c.Selected ? ", selected" : "")));
        string buttons = string.Join(ListSeparator, d.Buttons.Select(b =>
            GsxDialogSpeech.ButtonLabel(b) + " (" + b.Answer + ")"));
        string inputs = string.Join(ListSeparator, d.Inputs.Select(GsxDialogSpeech.InputLabel));

        string line =
            $"ev=dialog what=opened kind={(d.Kind == GsxDialogKind.Progress ? "progress" : "blocking")} n={Number(d.Number)} " +
            $"caption={GsxDiagnosticLog.Quote(d.Caption)} text={Capped(d.Text, MaxTextChars)} " +
            $"choices={GsxDiagnosticLog.Quote(choices)} buttons={GsxDiagnosticLog.Quote(buttons)} inputs={GsxDiagnosticLog.Quote(inputs)}";
        return d.ProgressPercent is int percent ? line + " percent=" + Number(percent) : line;
    }

    /// <param name="button">GSX's answer name of the pressed button.</param>
    /// <param name="choice">GSX's index of the chosen row, null when the dialog has no choices.</param>
    /// <param name="result"><c>ok</c>, <c>gone</c>, <c>changed</c>, <c>failed</c>, or <c>unknown</c> for an answer that went out and got no reply.</param>
    public static string FormatAnswered(int number, string button, int? choice, string result) =>
        $"ev=dialog what=answered n={Number(number)} button={Token(button)} " +
        $"choice={(choice is int c ? Number(c) : GsxDiagnosticLog.None)} result={Token(result)}";

    public static string FormatClosed(int number) => $"ev=dialog what=closed n={Number(number)}";

    /// <summary>
    /// GSX's page took the answer, and a later read still shows the same dialog
    /// (<see cref="GsxDialogWatcher.AnswerNotTaken"/>): once per answer, never per poll.
    /// </summary>
    public static string FormatNotTaken(int number) => $"ev=dialog what=not-taken n={Number(number)}";

    /// <summary>
    /// The reader script took the cursor off GSX's own text field (GDLG-12): once per dialog,
    /// on the first read that reports it. Without this line nothing shows that it happened.
    /// </summary>
    public static string FormatCursorOff(int number) => $"ev=dialog what=cursor-off n={Number(number)}";

    public static string FormatUnreadable(string? plain, string? html) =>
        $"ev=dialog what=unreadable text={Capped(plain, MaxTextChars)} html={Capped(html, MaxHtmlChars)}";

    /// <summary>Writes an already-built line to gsx.log.</summary>
    public static void Write(string body) => GsxDiagnosticLog.Write(body);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // Flattened BEFORE the cut, so the cap counts what the line will really hold.
    private static string Capped(string? value, int max)
    {
        string flat = GsxDiagnosticLog.Flatten(value).Trim();
        return GsxDiagnosticLog.Quote(flat.Length > max ? flat[..max] + "…" : flat);
    }

    // A name from GSX's page or one of our own result words: bare when it is one safe run,
    // quoted otherwise, so a space can never split the line.
    private static string Token(string? value)
    {
        string flat = GsxDiagnosticLog.Flatten(value).Trim();
        if (flat.Length == 0) return GsxDiagnosticLog.None;
        foreach (char c in flat)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return GsxDiagnosticLog.Quote(flat);
        return flat;
    }
}
