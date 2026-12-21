using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The <c>ev=dialog</c> lines in gsx.log: strict key=value on one line (GSX-12), input LABELS
/// and never a typed value, and no claim that anything was spoken (GSX-10).
/// </summary>
public class GsxDialogLogTests
{
    private static string Quoted(string line, string key)
    {
        var m = Regex.Match(line, key + "=\"([^\"]*)\"");
        Assert.True(m.Success, $"{key} is not a quoted value in: {line}");
        return m.Groups[1].Value;
    }

    [Fact]
    public void Opened_logs_the_whole_dialog()
    {
        var d = GsxDialogSample.Dialog(3, "Fuel", "Select fuel type:", choices: [("Jet-A1", false), ("AvGas", true)]);

        Assert.Equal(
            "ev=dialog what=opened kind=blocking n=3 caption=\"Fuel\" text=\"Select fuel type:\" "
            + "choices=\"0: Jet-A1 | 1: AvGas, selected\" buttons=\"OK (ok) | Cancel (cancel)\" inputs=(none)",
            GsxDialogLog.FormatOpened(d));
    }

    [Fact]
    public void Opened_names_a_progress_bar_and_its_percent()
    {
        var d = GsxDialogSample.Dialog(7, "Boarding", "Loading passengers...", buttons: [], percent: 40);

        Assert.Equal(
            "ev=dialog what=opened kind=progress n=7 caption=\"Boarding\" text=\"Loading passengers...\" "
            + "choices=(none) buttons=(none) inputs=(none) percent=40",
            GsxDialogLog.FormatOpened(d));
    }

    [Fact]
    public void Opened_logs_labels_never_values()
    {
        var d = GsxDialogSample.Dialog(4, "Flight Info", "Enter flight details:",
            inputs: [("Callsign", "SECRET"), ("", "SECRET2"), ("Fuel (kg)", "15000")]);

        string line = GsxDialogLog.FormatOpened(d);

        Assert.DoesNotContain("SECRET", line);
        Assert.DoesNotContain("15000", line);
        Assert.Equal("Callsign | Text | Fuel (kg)", Quoted(line, "inputs"));
    }

    [Fact]
    public void Opened_caps_a_long_text()
    {
        var d = GsxDialogSample.Dialog(1, "T", new string('x', 3000));

        string text = Quoted(GsxDialogLog.FormatOpened(d), "text");

        Assert.Equal(GsxDialogLog.MaxTextChars + 1, text.Length);
        Assert.EndsWith("…", text);
    }

    [Fact]
    public void Every_line_starts_with_ev_dialog_and_stays_on_one_line()
    {
        var d = GsxDialogSample.Dialog(2, "A \"quoted\"\ncaption", "Line one\r\nLine \"two\"\n\nLine three",
            choices: [("First\nrow", true)], inputs: [("La\nbel", "")], buttons: [("ok", "O\nK")]);
        string[] lines =
        [
            GsxDialogLog.FormatOpened(d),
            GsxDialogLog.FormatAnswered(2, "ok", 0, "ok"),
            GsxDialogLog.FormatClosed(2),
            GsxDialogLog.FormatUnreadable("Odd\nlayout \"x\"", "<div class=\"a\">\n<b>Odd</b></div>"),
            GsxDialogLog.FormatUnreadable("", ""),
            GsxDialogLog.FormatNotTaken(2),
            GsxDialogLog.FormatCursorOff(2),
        ];

        foreach (string line in lines)
        {
            Assert.StartsWith("ev=dialog what=", line);
            Assert.DoesNotContain('\n', line);
            Assert.DoesNotContain('\r', line);
            // Every value is a bare token or one quoted run: no quote inside a quoted value.
            Assert.Matches("^(\\S+=(\"[^\"]*\"|[^\\s\"]+))( \\S+=(\"[^\"]*\"|[^\\s\"]+))*$", line);
        }
        Assert.Equal("Line one Line 'two' Line three", Quoted(lines[0], "text"));
        Assert.Equal("ev=dialog what=unreadable text=(none) html=(none)", lines[4]);
    }

    [Fact]
    public void Answered_and_closed_have_bare_tokens()
    {
        Assert.Equal("ev=dialog what=answered n=7 button=ok choice=1 result=ok", GsxDialogLog.FormatAnswered(7, "ok", 1, "ok"));
        Assert.Equal("ev=dialog what=answered n=7 button=cancel choice=(none) result=gone", GsxDialogLog.FormatAnswered(7, "cancel", null, "gone"));
        Assert.Equal("ev=dialog what=closed n=7", GsxDialogLog.FormatClosed(7));
        Assert.Equal("ev=dialog what=not-taken n=7", GsxDialogLog.FormatNotTaken(7));
        Assert.Equal("ev=dialog what=cursor-off n=7", GsxDialogLog.FormatCursorOff(7));
    }

    [Fact]
    public void A_button_name_with_a_space_is_quoted()
    {
        // The name comes from GSX's page; a bare value with a space would split the line.
        Assert.Equal(
            "ev=dialog what=answered n=1 button=\"try again\" choice=(none) result=failed",
            GsxDialogLog.FormatAnswered(1, "try again", null, "failed"));
        Assert.Equal(
            "ev=dialog what=answered n=1 button=(none) choice=(none) result=failed",
            GsxDialogLog.FormatAnswered(1, "", null, "failed"));
    }

    [Fact]
    public void Unreadable_caps_the_markup()
    {
        string line = GsxDialogLog.FormatUnreadable("Odd layout", new string('h', 9000));

        Assert.Equal(GsxDialogLog.MaxHtmlChars + 1, Quoted(line, "html").Length);
        Assert.Equal("Odd layout", Quoted(line, "text"));
    }

    [Fact]
    public void Numbers_are_invariant_under_a_comma_decimal_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("ev=dialog what=closed n=-12345", GsxDialogLog.FormatClosed(-12345));
            Assert.Equal("ev=dialog what=not-taken n=12345", GsxDialogLog.FormatNotTaken(12345));
            Assert.Equal("ev=dialog what=cursor-off n=12345", GsxDialogLog.FormatCursorOff(12345));
            Assert.Equal("ev=dialog what=answered n=12345 button=ok choice=1000 result=ok", GsxDialogLog.FormatAnswered(12345, "ok", 1000, "ok"));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
