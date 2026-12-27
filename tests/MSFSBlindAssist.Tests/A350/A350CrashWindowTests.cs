using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350CrashWindowTests
{
    // The state as captured (automatic reporting on, the guide block not displayed): 7 lines.
    private static readonly string[] Captured =
    {
        "The WASM module has encountered a fatal error and stopped responding.",
        "If you are reporting this crash, include the manifest ID below with your report.",
        "Manifest ID",
        "1234567890",
        "Automatic reporting",
        "ENABLED",
        "This crash has been submitted automatically."
    };

    // CONSTRUCTED, never measured: the guide block shown as well.
    private static readonly string[] Shown =
    {
        "The WASM module has encountered a fatal error and stopped responding.",
        "If you are reporting this crash, include the manifest ID below with your report.",
        "Manifest ID",
        "1234567890",
        "Automatic reporting",
        "ENABLED",
        "This crash has been submitted automatically.",
        "Reporting guide",
        "forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/"
    };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public void Lines_of_nothing_are_empty(string? answer)
    {
        Assert.Empty(A350CrashWindow.Lines(answer));
        Assert.False(A350CrashWindow.Shown(A350CrashWindow.Lines(answer)));
        Assert.Null(A350CrashWindow.Said(A350CrashWindow.Lines(answer)));
    }

    [Fact]
    public void Lines_split_the_answer()
    {
        var lines = A350CrashWindow.Lines(string.Join("\n", Shown));
        Assert.Equal(Shown, lines);
        Assert.True(A350CrashWindow.Shown(lines));
    }

    [Fact]
    public void The_sentence_is_the_main_message_the_manifest_and_the_reporting_line()
    {
        const string expected = "The WASM module has encountered a fatal error and stopped responding. Manifest ID 1234567890. " +
                                "This crash has been submitted automatically.";
        Assert.Equal(expected, A350CrashWindow.Said(Captured));
        Assert.Equal(expected, A350CrashWindow.Said(Shown));
    }

    [Fact]
    public void A_manifest_label_without_a_number_is_not_said()
    {
        var lines = new[] { Captured[0], "Manifest ID", "Automatic reporting", "ENABLED", Captured[6] };
        Assert.Equal(Captured[0] + " " + Captured[6], A350CrashWindow.Said(lines));
    }

    [Fact]
    public void A_manifest_label_as_the_last_line_is_not_said()
    {
        Assert.Equal(Captured[0], A350CrashWindow.Said(new[] { Captured[0], "Manifest ID" }));
    }

    [Fact]
    public void A_web_address_is_never_the_reporting_sentence()
    {
        var lines = new[] { Captured[0], "Automatic reporting", "DISABLED", "forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/" };
        Assert.Equal(Captured[0], A350CrashWindow.Said(lines));
        lines = new[] { Captured[0], "Automatic reporting", "DISABLED", "Reporting guide" };
        Assert.Equal(Captured[0], A350CrashWindow.Said(lines));
    }

    [Fact]
    public void Without_a_manifest_the_sentence_is_the_main_message()
    {
        var lines = new[]
        {
            "The WASM module has encountered a fatal error and stopped responding.",
            "Automatic reporting", "DISABLED",
            "Reporting guide", "forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/"
        };
        Assert.Equal("The WASM module has encountered a fatal error and stopped responding.", A350CrashWindow.Said(lines));
    }

    // As the aircraft showed it on 2026-12-26 (automatic reporting off): the script's own answer, line for line.
    private const string LiveReportingOff =
        "The WASM module has encountered a fatal error and stopped responding.\n" +
        "Automatic reporting\n" +
        "DISABLED\n" +
        "Nothing has been sent, and no manifest ID was recorded. Do not restart the flight yet - report this crash manually using the guide below.\n" +
        "Reporting guide\n" +
        "forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/";

    [Fact]
    public void With_reporting_off_the_call_out_is_the_two_sentences_and_the_windows_row_adds_the_guides_address()
    {
        var lines = A350CrashWindow.Lines(LiveReportingOff);
        const string said = "The WASM module has encountered a fatal error and stopped responding. " +
            "Nothing has been sent, and no manifest ID was recorded. Do not restart the flight yet - report this crash manually using the guide below.";
        Assert.Equal(said, A350CrashWindow.Said(lines));
        Assert.Equal(said + " Reporting guide: forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/", A350CrashWindow.Row(lines));
    }

    [Fact]
    public void A_window_that_shows_no_guide_has_the_call_outs_words_as_its_row()
    {
        Assert.Equal(A350CrashWindow.Said(Captured), A350CrashWindow.Row(Captured));
        Assert.Equal(A350CrashWindow.Said(Captured), A350CrashWindow.Row(Captured.Append("Reporting guide").ToArray()));
        Assert.Null(A350CrashWindow.Row(Array.Empty<string>()));
    }

    [Fact]
    public void The_manifest_number_is_said_as_printed_under_de_DE()
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            string? said = A350CrashWindow.Said(Shown);
            Assert.NotNull(said);
            Assert.Contains("Manifest ID 1234567890.", said);
            Assert.DoesNotContain("1.234.567.890", said);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void The_watch_says_it_once()
    {
        var watch = new A350CrashWatch();
        string? first = watch.Observe(Shown);
        Assert.NotNull(first);
        Assert.True(watch.Showing);
        Assert.Null(watch.Observe(Shown));
        Assert.Null(watch.Observe(Shown));
    }

    [Fact]
    public void The_watch_is_ready_again_after_the_window_has_gone()
    {
        var watch = new A350CrashWatch();
        Assert.NotNull(watch.Observe(Shown));
        Assert.Null(watch.Observe(Array.Empty<string>()));
        Assert.False(watch.Showing);
        Assert.NotNull(watch.Observe(Shown));
    }

    [Fact]
    public void The_script_is_ES5_and_is_one_expression()
    {
        string js = A350CrashWindow.ReadJs;
        Assert.DoesNotContain("=>", js);
        Assert.DoesNotMatch(new Regex(@"\b(let|const)\b"), js);
        Assert.DoesNotContain("`", js);
        string body = Regex.Replace(js, @"^(\s|//[^\n]*\n|/\*.*?\*/)*", "", RegexOptions.Singleline);
        Assert.StartsWith("(function", body);
    }
}
