using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>Builds the reader script's JSON for a dialog, for tests that need one.</summary>
internal static class GsxDialogSample
{
    public static string Json(
        int n, string caption, string text,
        (string Text, bool Selected)[]? choices = null,
        (string Label, string Value)[]? inputs = null,
        (string Answer, string Text)[]? buttons = null,
        int? percent = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["present"] = true,
            ["n"] = n,
            ["caption"] = caption,
            ["text"] = text,
            ["choices"] = (choices ?? []).Select((c, i) => new { index = i, text = c.Text, selected = c.Selected }),
            ["inputs"] = (inputs ?? []).Select((f, i) => new { index = i, label = f.Label, value = f.Value }),
            ["buttons"] = (buttons ?? [("ok", "OK"), ("cancel", "Cancel")]).Select(b => new { answer = b.Answer, text = b.Text }),
            ["progress"] = percent is int p ? new { percent = p } : null,
            ["plain"] = text,
        });

    public static GsxDialog Dialog(
        int n, string caption, string text,
        (string Text, bool Selected)[]? choices = null,
        (string Label, string Value)[]? inputs = null,
        (string Answer, string Text)[]? buttons = null,
        int? percent = null) =>
        GsxDialog.Parse(Json(n, caption, text, choices, inputs, buttons, percent));
}

/// <summary>
/// The sentences spoken for a GSX handler dialog. The exact wording is the contract: a pilot
/// who cannot see the dialog has only these words to answer it by.
/// </summary>
public class GsxDialogSpeechTests
{
    private static readonly GsxDialog Fuel = GsxDialogSample.Dialog(
        3, "Fuel", "Select fuel type:", choices: [("Jet-A1", true), ("AvGas", false)]);

    [Fact]
    public void Full_reads_the_whole_choice_dialog()
    {
        Assert.Equal(
            "GSX dialog: Fuel. Select fuel type: Choices: 1 Jet-A1, selected; 2 AvGas. Buttons: OK, Cancel. Open Access GSX to answer.",
            GsxDialogSpeech.Full(Fuel));
    }

    [Fact]
    public void Full_leaves_out_what_the_dialog_does_not_have()
    {
        var d = GsxDialogSample.Dialog(1, "Pushback", "Override pushback direction?", buttons: [("yes", "Yes"), ("no", "No")]);

        Assert.Equal(
            "GSX dialog: Pushback. Override pushback direction? Buttons: Yes, No. Open Access GSX to answer.",
            GsxDialogSpeech.Full(d));
    }

    [Fact]
    public void Full_survives_a_dialog_without_a_message()
    {
        var d = GsxDialogSample.Dialog(1, "GSX", "", inputs: [("Fuel (kg)", "15000")]);

        Assert.Equal(
            "GSX dialog: GSX. Text fields: Fuel (kg). Buttons: OK, Cancel. Open Access GSX to answer.",
            GsxDialogSpeech.Full(d));
        Assert.Equal("", GsxDialogSpeech.Message(d));
    }

    [Theory]
    [InlineData("Apply de-icing", "Apply de-icing.")]
    [InlineData("Apply de-icing?", "Apply de-icing?")]
    [InlineData("Done!", "Done!")]
    [InlineData("Done.", "Done.")]
    [InlineData("Enter flight details:", "Enter flight details:")]
    [InlineData("  padded  ", "padded.")]
    public void A_message_without_end_punctuation_gets_a_period(string text, string spoken)
    {
        Assert.Equal(spoken, GsxDialogSpeech.Message(GsxDialogSample.Dialog(1, "T", text)));
    }

    [Fact]
    public void Message_joins_lines()
    {
        Assert.Equal("A B C.", GsxDialogSpeech.Message(GsxDialogSample.Dialog(1, "T", "A\n\nB \r\n C")));
        Assert.Equal("A B C", GsxDialogSpeech.OneLine("\n A\n\n\tB \r\n C\n"));
        Assert.Equal("", GsxDialogSpeech.OneLine(" \n \r\n "));
    }

    [Fact]
    public void Progress_drops_a_default_caption()
    {
        Assert.Equal(
            "GSX: Boarding. Loading passengers...",
            GsxDialogSpeech.Progress(GsxDialogSample.Dialog(7, "Boarding", "Loading passengers...", percent: 40)));
        Assert.Equal(
            "GSX: Please wait.",
            GsxDialogSpeech.Progress(GsxDialogSample.Dialog(7, "GSX", "Please wait", percent: 0)));
        Assert.Equal(
            "GSX: Boarding.",
            GsxDialogSpeech.Progress(GsxDialogSample.Dialog(7, "Boarding", "", percent: 0)));
    }

    [Fact]
    public void Unreadable_has_two_forms()
    {
        Assert.Equal(
            "GSX is showing a dialog in the simulator that MSFS Blind Assist cannot read.",
            GsxDialogSpeech.Unreadable(""));
        Assert.Equal(
            "GSX is showing a dialog in the simulator that MSFS Blind Assist cannot read.",
            GsxDialogSpeech.Unreadable(" \n "));
        Assert.Equal(
            "GSX is showing a dialog in the simulator that MSFS Blind Assist cannot answer. It says: Pick a truck Towbar OK.",
            GsxDialogSpeech.Unreadable("Pick a truck\nTowbar\nOK"));
    }

    [Fact]
    public void Text_fields_use_their_labels_or_Text()
    {
        var d = GsxDialogSample.Dialog(4, "Flight Info", "Enter flight details:",
            inputs: [("Callsign", "DAL123"), ("", "typed"), ("Fuel (kg)", "15000")]);

        Assert.Equal(
            "GSX dialog: Flight Info. Enter flight details: Text fields: Callsign, Text, Fuel (kg). Buttons: OK, Cancel. Open Access GSX to answer.",
            GsxDialogSpeech.Full(d));
        Assert.Equal("Text", GsxDialogSpeech.InputLabel(d.Inputs[1]));
        Assert.Equal("Fuel (kg)", GsxDialogSpeech.InputLabel(d.Inputs[2]));
    }

    [Fact]
    public void Full_never_speaks_a_text_fields_value()
    {
        // A default can be the pilot's own earlier entry; the window shows it, speech and logs do not.
        var d = GsxDialogSample.Dialog(4, "Flight Info", "Enter:", inputs: [("Callsign", "SECRET")]);

        Assert.DoesNotContain("SECRET", GsxDialogSpeech.Full(d));
    }

    [Fact]
    public void A_button_without_a_label_is_called_by_its_answer()
    {
        var d = GsxDialogSample.Dialog(1, "T", "Go?", buttons: [("ok", " "), ("cancel", "Cancel")]);

        Assert.Equal("ok", GsxDialogSpeech.ButtonLabel(d.Buttons[0]));
        Assert.Equal("Cancel", GsxDialogSpeech.ButtonLabel(d.Buttons[1]));
        Assert.EndsWith("Buttons: ok, Cancel. Open Access GSX to answer.", GsxDialogSpeech.Full(d));
    }

    [Fact]
    public void StatusLine_says_GSX_is_waiting_only_while_a_dialog_is_pending()
    {
        const string status = "Status: Connected to GSX | Couatl started";

        Assert.Equal(status, GsxDialogSpeech.StatusLine(status, dialogPending: false));
        Assert.Equal(
            "Status: Connected to GSX | Couatl started | Waiting for an answer to a GSX dialog.",
            GsxDialogSpeech.StatusLine(status, dialogPending: true));
    }

    [Fact]
    public void StatusLine_keeps_saying_that_GSX_shows_a_dialog_the_app_cannot_answer()
    {
        // That dialog is announced once; after that the status line is the only place it shows.
        const string status = "Status: Connected to GSX | Couatl started";

        Assert.Equal(
            "Status: Connected to GSX | Couatl started | GSX is showing a dialog that MSFS Blind Assist cannot answer.",
            GsxDialogSpeech.StatusLine(status, dialogPending: false, dialogUnreadable: true));
        Assert.Equal(status, GsxDialogSpeech.StatusLine(status, dialogPending: false, dialogUnreadable: false));
    }

    [Fact]
    public void An_answer_GSX_has_not_acted_on_is_not_called_failed()
    {
        // GSX's page took it: a progress bar's Cancel, or a busy GSX, can act on it later.
        Assert.Equal("GSX has not acted on your answer yet.", GsxDialogSpeech.AnswerNotActedOn);
        Assert.NotEqual(GsxDialogSpeech.AnswerFailed, GsxDialogSpeech.AnswerNotActedOn);
    }

    [Theory]
    // The reader has read the message box's first displayed line; the app adds what follows it.
    [InlineData("First line\r\nSecond line", 12, "Second line.")]
    [InlineData("A long first line that wraps here and goes on", 34, "and goes on.")]
    [InlineData("One\r\n\r\nThree?", 5, "Three?")]
    [InlineData("Only line", -1, "")]
    [InlineData("Only line", 9, "")]
    [InlineData("Line\r\n", 6, "")]
    public void MessageFrom_is_the_message_after_what_the_reader_read(string shown, int start, string expected)
    {
        Assert.Equal(expected, GsxDialogSpeech.MessageFrom(shown, start));
    }

    [Fact]
    public void PercentText_is_invariant_under_a_comma_decimal_culture()
    {
        string expectedFull = GsxDialogSpeech.Full(Fuel);
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("40 %", GsxDialogSpeech.PercentText(40));
            Assert.Equal("100 %", GsxDialogSpeech.PercentText(100));
            Assert.Equal(expectedFull, GsxDialogSpeech.Full(Fuel));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }
}
