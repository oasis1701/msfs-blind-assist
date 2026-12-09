using System.Text.Json;

namespace MSFSBlindAssist.Services.Gsx.Dialogs;

/// <summary>What one read of GSX's dialog page found.</summary>
public enum GsxDialogState
{
    /// <summary>GSX shows no dialog.</summary>
    NoDialog,
    /// <summary>A dialog whose parts were all understood.</summary>
    Readable,
    /// <summary>A dialog is showing, but its layout is not one the reader knows.</summary>
    Unreadable,
    /// <summary>The read itself failed (no answer, not JSON, the script reported an error).</summary>
    ReadFailed,
}

/// <summary>Whether a dialog holds GSX's script until it is answered.</summary>
public enum GsxDialogKind
{
    /// <summary>messageBox, inputBox, choiceBox: the script waits for a button.</summary>
    Blocking,
    /// <summary>progressBar: the script keeps running; the only answer is an optional Cancel.</summary>
    Progress,
}

/// <summary>One row of a choiceBox. <paramref name="Index"/> is GSX's own number for it.</summary>
public sealed record GsxDialogChoice(int Index, string Text, bool Selected);

/// <summary>One text field of an inputBox. <paramref name="Index"/> is GSX's own number for it.</summary>
public sealed record GsxDialogInput(int Index, string Label, string Value);

/// <summary>One button. <paramref name="Answer"/> is the name GSX's page answers with ("ok", "cancel", "yes", "no"); <paramref name="Text"/> is its label as GSX shows it.</summary>
public sealed record GsxDialogButton(string Answer, string Text);

/// <summary>
/// A dialog an airport or aircraft profile asked GSX to show (messageBox, inputBox, choiceBox,
/// progressBar), as coherent-gsx-dialog-agent.js read it from GSX's in-sim panel.
/// </summary>
public sealed class GsxDialog
{
    /// <summary>The caption GSX itself uses when the profile gave none.</summary>
    public const string DefaultCaption = "GSX";

    private static readonly GsxDialog Failed = new(GsxDialogState.ReadFailed);
    private static readonly GsxDialog Absent = new(GsxDialogState.NoDialog);

    public GsxDialogState State { get; }

    /// <summary>GSX's running number for the dialog; a new dialog gets a new one.</summary>
    public int Number { get; }

    public string Caption { get; } = DefaultCaption;

    /// <summary>The message, character for character as the page holds it: the answer script compares it (GDLG-3).</summary>
    public string Text { get; } = "";

    public IReadOnlyList<GsxDialogChoice> Choices { get; } = Array.Empty<GsxDialogChoice>();
    public IReadOnlyList<GsxDialogInput> Inputs { get; } = Array.Empty<GsxDialogInput>();
    public IReadOnlyList<GsxDialogButton> Buttons { get; } = Array.Empty<GsxDialogButton>();

    /// <summary>Null when the dialog has no gauge; else 0..100.</summary>
    public int? ProgressPercent { get; }

    /// <summary>All text of the layout, one line per piece. What is spoken for an unreadable dialog.</summary>
    public string PlainText { get; } = "";

    /// <summary>An unreadable dialog's markup, for the log (input values already removed by the script); "" otherwise.</summary>
    public string Html { get; } = "";

    /// <summary>
    /// True once the reader script has taken the cursor off GSX's own text field for this
    /// dialog (GDLG-12): on the read that did it and on every later read of that dialog, so a
    /// read that was lost cannot take the news with it. Not part of what makes two reads the
    /// same dialog; <c>GsxDialogWatcher</c> logs it once per dialog.
    /// </summary>
    public bool CursorTakenOff { get; }

    public GsxDialogKind Kind => ProgressPercent.HasValue ? GsxDialogKind.Progress : GsxDialogKind.Blocking;

    /// <summary>Position in <see cref="Choices"/> of the selected row, -1 when none is.</summary>
    public int SelectedChoiceIndex
    {
        get
        {
            for (int i = 0; i < Choices.Count; i++)
                if (Choices[i].Selected) return i;
            return -1;
        }
    }

    /// <summary>
    /// GSX's own number for the row at <paramref name="position"/> in <see cref="Choices"/>, null
    /// when there is no such row. An answer carries this number, never the position: GSX numbers
    /// the rows itself, and nothing says its numbers start at 0 or have no gaps.
    /// </summary>
    public int? ChoiceIndexAt(int position) =>
        position >= 0 && position < Choices.Count ? Choices[position].Index : null;

    private GsxDialog(GsxDialogState state) => State = state;

    private GsxDialog(string plainText, string html)
    {
        State = GsxDialogState.Unreadable;
        PlainText = plainText;
        Html = html;
    }

    private GsxDialog(JsonElement root)
    {
        State = GsxDialogState.Readable;
        Number = Int(root, "n") ?? 0;
        string caption = Str(root, "caption").Trim();
        if (caption.Length > 0) Caption = caption;
        Text = Str(root, "text");
        PlainText = Str(root, "plain");
        CursorTakenOff = Bool(root, "cursorOff");

        var choices = new List<GsxDialogChoice>();
        foreach (var e in Objects(root, "choices"))
            if (Int(e, "index") is int index)
                choices.Add(new GsxDialogChoice(index, Str(e, "text"), Bool(e, "selected")));
        Choices = choices;

        var inputs = new List<GsxDialogInput>();
        foreach (var e in Objects(root, "inputs"))
            if (Int(e, "index") is int index)
                inputs.Add(new GsxDialogInput(index, Str(e, "label"), Str(e, "value")));
        Inputs = inputs;

        var buttons = new List<GsxDialogButton>();
        foreach (var e in Objects(root, "buttons"))
        {
            string answer = Str(e, "answer");
            if (answer.Length > 0) buttons.Add(new GsxDialogButton(answer, Str(e, "text")));
        }
        Buttons = buttons;

        if (root.TryGetProperty("progress", out var progress) && progress.ValueKind == JsonValueKind.Object)
            ProgressPercent = Percent(progress);
    }

    /// <summary>
    /// Parses what the reader script returned. Never throws: the script runs inside another
    /// program's page, so anything can come back, and a bad read is a state, not an error.
    /// </summary>
    public static GsxDialog Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Failed;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Failed;
            if (root.TryGetProperty("error", out _)) return Failed;
            if (!root.TryGetProperty("present", out var present)) return Failed;
            if (present.ValueKind == JsonValueKind.False) return Absent;
            if (present.ValueKind != JsonValueKind.True) return Failed;
            if (Bool(root, "unreadable")) return new GsxDialog(Str(root, "plain"), Str(root, "html"));
            return new GsxDialog(root);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            return Failed;
        }
    }

    private static string Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int? Int(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : null;

    private static IEnumerable<JsonElement> Objects(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array) yield break;
        foreach (var e in array.EnumerateArray())
            if (e.ValueKind == JsonValueKind.Object) yield return e;
    }

    private static int Percent(JsonElement progress)
    {
        if (!progress.TryGetProperty("percent", out var v) || v.ValueKind != JsonValueKind.Number) return 0;
        if (!v.TryGetDouble(out double percent) || double.IsNaN(percent) || double.IsInfinity(percent)) return 0;
        return (int)Math.Clamp(Math.Round(percent, MidpointRounding.AwayFromZero), 0, 100);
    }
}
