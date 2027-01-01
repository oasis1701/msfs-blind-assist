using System.Globalization;
using System.Text;

namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>
/// The sentences spoken for a GSX handler dialog, and the labels its answer window shows. Pure
/// text: who speaks what, and when, is <c>MainForm</c>'s and <c>GsxDialogForm</c>'s business.
/// A text field's VALUE is never part of a sentence: the window shows it, speech and logs do not.
/// </summary>
public static class GsxDialogSpeech
{
    /// <summary>The answer was refused because GSX shows another dialog now, or none.</summary>
    public const string AnswerGone = "GSX no longer shows this dialog.";

    /// <summary>The answer could not be delivered.</summary>
    public const string AnswerFailed = "Could not answer the GSX dialog.";

    /// <summary>
    /// GSX's page took the answer, or may have, and the dialog is still showing seconds later.
    /// Not "failed": a progress bar's Cancel is acted on when the profile's script next looks
    /// at it, and a busy GSX acts late (GDLG-11).
    /// </summary>
    public const string AnswerNotActedOn = "GSX has not acted on your answer yet.";

    /// <summary>Added to Access GSX's status line while a blocking dialog is open.</summary>
    public const string StatusSuffix = "Waiting for an answer to a GSX dialog.";

    /// <summary>Added to Access GSX's status line while GSX shows a dialog that was reported as unreadable.</summary>
    public const string UnreadableStatusSuffix = "GSX is showing a dialog that MSFS Blind Assist cannot answer.";

    private const string DefaultInputLabel = "Text";

    /// <summary>
    /// Access GSX's status line: the service's own, plus <see cref="StatusSuffix"/> while GSX
    /// waits for an answer, or <see cref="UnreadableStatusSuffix"/> while it shows a dialog the
    /// app cannot answer, joined the way that line joins its parts.
    /// </summary>
    public static string StatusLine(string status, bool dialogPending, bool dialogUnreadable = false) =>
        dialogPending ? status + " | " + StatusSuffix
        : dialogUnreadable ? status + " | " + UnreadableStatusSuffix
        : status;

    /// <summary>The message alone, for a window that took the keyboard: the reader says the rest.</summary>
    public static string Message(GsxDialog d) => Sentence(OneLine(d.Text));

    /// <summary>
    /// The message from position <paramref name="start"/> of the text the window shows, for a
    /// reader that has just read what comes before it (CORE-7). "" when nothing is left, and
    /// for a <paramref name="start"/> below zero, which is how a text box says it has no such line.
    /// </summary>
    public static string MessageFrom(string shown, int start) =>
        string.IsNullOrEmpty(shown) || start < 0 || start >= shown.Length ? "" : Sentence(OneLine(shown[start..]));

    /// <summary>The whole dialog, for when Windows refused to bring its window to the front.</summary>
    public static string Full(GsxDialog d)
    {
        var sb = new StringBuilder("GSX dialog: ").Append(Sentence(OneLine(d.Caption)));
        AppendPart(sb, Message(d));

        if (d.Choices.Count > 0)
        {
            var rows = new List<string>(d.Choices.Count);
            for (int i = 0; i < d.Choices.Count; i++)
            {
                string row = (i + 1).ToString(CultureInfo.InvariantCulture) + " " + OneLine(d.Choices[i].Text);
                rows.Add(d.Choices[i].Selected ? row + ", selected" : row);
            }
            AppendPart(sb, "Choices: " + string.Join("; ", rows) + ".");
        }
        if (d.Inputs.Count > 0)
            AppendPart(sb, "Text fields: " + string.Join(", ", d.Inputs.Select(InputLabel)) + ".");
        if (d.Buttons.Count > 0)
            AppendPart(sb, "Buttons: " + string.Join(", ", d.Buttons.Select(ButtonLabel)) + ".");

        AppendPart(sb, "Open Access GSX to answer.");
        return sb.ToString();
    }

    /// <summary>A progress bar appearing, or changing its message.</summary>
    public static string Progress(GsxDialog d)
    {
        var sb = new StringBuilder("GSX:");
        if (!string.Equals(d.Caption, GsxDialog.DefaultCaption, StringComparison.Ordinal))
            AppendPart(sb, Sentence(OneLine(d.Caption)));
        AppendPart(sb, Message(d));
        return sb.ToString();
    }

    /// <summary>A dialog nothing can be answered on: with its text when the page had any.</summary>
    public static string Unreadable(string? plain)
    {
        string text = OneLine(plain);
        return text.Length == 0
            ? "GSX is showing a dialog in the simulator that MSFS Blind Assist cannot read."
            : "GSX is showing a dialog in the simulator that MSFS Blind Assist cannot answer. It says: " + Sentence(text);
    }

    /// <summary>"40 %", the way GSX's own gauge writes it, whatever the PC's culture (CORE-21).</summary>
    public static string PercentText(int percent) => percent.ToString(CultureInfo.InvariantCulture) + " %";

    /// <summary>A text field's name: GSX's label, or "Text" when it gave none.</summary>
    public static string InputLabel(GsxDialogInput input)
    {
        string label = OneLine(input.Label);
        return label.Length == 0 ? DefaultInputLabel : label;
    }

    /// <summary>A button's name: GSX's label, or its answer name when the label is empty.</summary>
    public static string ButtonLabel(GsxDialogButton button)
    {
        string label = OneLine(button.Text);
        return label.Length == 0 ? button.Answer : label;
    }

    /// <summary>Lines trimmed, empty ones dropped, the rest joined by one space.</summary>
    public static string OneLine(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(trimmed);
        }
        return sb.ToString();
    }

    // GSX's messages end as their author left them: a question keeps its mark, a prompt its
    // colon, and anything else gets the period that separates it from the next sentence.
    private static string Sentence(string text) =>
        text.Length == 0 || text[^1] is '.' or '!' or '?' or ':' ? text : text + ".";

    private static void AppendPart(StringBuilder sb, string part)
    {
        if (part.Length == 0) return;
        sb.Append(' ').Append(part);
    }
}
