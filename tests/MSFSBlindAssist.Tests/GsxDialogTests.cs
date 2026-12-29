using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="GsxDialog.Parse"/> turns what coherent-gsx-dialog-agent.js returns into the model
/// the tracker, the speech and the answer window work on. The agent runs in GSX's own page, so
/// its output is another program's data: Parse has to survive anything it is handed.
/// </summary>
public class GsxDialogTests
{
    // What the agent returns for tools/gsx-dialog-test/fixtures/choice-egll.html (captured live at
    // EGLL on 2026-12-08), `plain` shortened.
    internal const string EgllJson = """{"present":true,"n":1,"caption":"iniBuilds EGLL London Heathrow - GSX Profile","text":"WELCOME TO iniBuilds EGLL London Heathrow!\n\nNEW FEATURE:\nThis profile can automatically select the ground handling, catering\nand fueling company based on your airline.\n\nWHICH METHOD WOULD YOU LIKE TO USE?\n\nAUTOMATIC (SIMBRIEF):\n- Reads your SimBrief airline ICAO code\n- Auto-selects the correct company at this airport\n- Skips the operator picker when a single operator matches\n- If there’s no match, GSX will show the operator list\n\nMANUAL (OPERATOR LIST):\n- GSX always shows the operator list\n- You choose the company each time\n\nYour choice is remembered for future visits to all RW GSX Profiles\nwith this feature.","choices":[{"index":0,"text":"AUTOMATIC (RECOMMENDED)","selected":true},{"index":1,"text":"MANUAL","selected":false}],"inputs":[],"buttons":[{"answer":"ok","text":"OK"},{"answer":"cancel","text":"Cancel"}],"progress":null,"plain":"WELCOME TO iniBuilds EGLL London Heathrow!\nAUTOMATIC (RECOMMENDED)\nMANUAL\nOK\nCancel"}""";

    internal const string InputsJson = """{"present":true,"n":4,"caption":"Flight Info","text":"Enter flight details:","choices":[],"inputs":[{"index":0,"label":"Callsign","value":"DAL123"},{"index":1,"label":"Gate","value":""},{"index":2,"label":"Fuel (kg)","value":"15000"}],"buttons":[{"answer":"ok","text":"OK"},{"answer":"cancel","text":"Cancel"}],"progress":null,"plain":"Enter flight details:"}""";

    internal static string ProgressJson(string percent, string text = "Loading passengers...", int n = 7, bool cancel = true) =>
        "{\"present\":true,\"n\":" + n + ",\"caption\":\"Boarding\",\"text\":\"" + text + "\",\"choices\":[],\"inputs\":[],\"buttons\":["
        + (cancel ? "{\"answer\":\"cancel\",\"text\":\"Cancel\"}" : "")
        + "],\"progress\":{\"percent\":" + percent + "},\"plain\":\"" + text + "\"}";

    [Fact]
    public void Parse_reads_the_live_choice_dialog()
    {
        var d = GsxDialog.Parse(EgllJson);

        Assert.Equal(GsxDialogState.Readable, d.State);
        Assert.Equal(1, d.Number);
        Assert.Equal("iniBuilds EGLL London Heathrow - GSX Profile", d.Caption);
        Assert.StartsWith("WELCOME TO iniBuilds EGLL London Heathrow!\n\nNEW FEATURE:", d.Text);
        Assert.EndsWith("with this feature.", d.Text);
        Assert.Equal(
            new[] { new GsxDialogChoice(0, "AUTOMATIC (RECOMMENDED)", true), new GsxDialogChoice(1, "MANUAL", false) },
            d.Choices);
        Assert.Equal(0, d.SelectedChoiceIndex);
        Assert.Equal(new[] { new GsxDialogButton("ok", "OK"), new GsxDialogButton("cancel", "Cancel") }, d.Buttons);
        Assert.Empty(d.Inputs);
        Assert.Null(d.ProgressPercent);
        Assert.Equal(GsxDialogKind.Blocking, d.Kind);
        Assert.EndsWith("OK\nCancel", d.PlainText);
    }

    [Fact]
    public void ChoiceIndexAt_gives_GSX_its_own_index_not_the_list_position()
    {
        // GSX numbers the rows itself; nothing says the numbers start at 0 or have no gaps.
        // The window shows the rows by position, and the answer must carry GSX's number.
        var d = GsxDialog.Parse(
            "{\"present\":true,\"n\":5,\"text\":\"Which truck?\",\"choices\":["
            + "{\"index\":3,\"text\":\"Small\",\"selected\":false},{\"index\":7,\"text\":\"Large\",\"selected\":true}],"
            + "\"buttons\":[{\"answer\":\"ok\",\"text\":\"OK\"}]}");

        Assert.Equal(1, d.SelectedChoiceIndex);
        Assert.Equal(3, d.ChoiceIndexAt(0));
        Assert.Equal(7, d.ChoiceIndexAt(1));
        Assert.Equal(7, d.ChoiceIndexAt(d.SelectedChoiceIndex));
        Assert.Null(d.ChoiceIndexAt(-1));
        Assert.Null(d.ChoiceIndexAt(2));
        Assert.Null(GsxDialog.Parse(InputsJson).ChoiceIndexAt(0));
    }

    [Fact]
    public void Parse_reads_inputs_and_progress()
    {
        var inputs = GsxDialog.Parse(InputsJson);
        Assert.Equal(
            new[] { new GsxDialogInput(0, "Callsign", "DAL123"), new GsxDialogInput(1, "Gate", ""), new GsxDialogInput(2, "Fuel (kg)", "15000") },
            inputs.Inputs);
        Assert.Equal(GsxDialogKind.Blocking, inputs.Kind);
        Assert.Equal(-1, inputs.SelectedChoiceIndex);

        var progress = GsxDialog.Parse(ProgressJson("40"));
        Assert.Equal(GsxDialogState.Readable, progress.State);
        Assert.Equal(GsxDialogKind.Progress, progress.Kind);
        Assert.Equal(40, progress.ProgressPercent);
        Assert.Equal("Loading passengers...", progress.Text);
        Assert.Equal(new[] { new GsxDialogButton("cancel", "Cancel") }, progress.Buttons);
    }

    [Fact]
    public void Parse_reads_that_the_cursor_was_taken_off_GSXs_text_field()
    {
        // GDLG-12: the reader says so on the one read that did it.
        string took = InputsJson.Replace("\"plain\":", "\"cursorOff\":true,\"plain\":");

        Assert.True(GsxDialog.Parse(took).CursorTakenOff);
        Assert.False(GsxDialog.Parse(InputsJson).CursorTakenOff);
        Assert.False(GsxDialog.Parse("{\"present\":false,\"cursorOff\":true}").CursorTakenOff);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("1")]
    [InlineData("\"true\"")]
    [InlineData("null")]
    public void Only_a_true_says_the_cursor_was_taken_off(string value)
    {
        var d = GsxDialog.Parse(InputsJson.Replace("\"plain\":", "\"cursorOff\":" + value + ",\"plain\":"));

        Assert.Equal(GsxDialogState.Readable, d.State);
        Assert.False(d.CursorTakenOff);
    }

    [Theory]
    [InlineData("250", 100)]
    [InlineData("-5", 0)]
    [InlineData("39.6", 40)]
    [InlineData("1e400", 0)]
    [InlineData("\"forty\"", 0)]
    public void Parse_clamps_percent(string percent, int expected)
    {
        var d = GsxDialog.Parse(ProgressJson(percent));

        Assert.Equal(expected, d.ProgressPercent);
        Assert.Equal(GsxDialogKind.Progress, d.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("{\"present\":\"yes\"}")]
    [InlineData("{\"error\":\"x\"}")]
    [InlineData("{\"present\":true,\"error\":\"boom\"}")]
    [InlineData("{\"present\":true,\"n\":1,\"text\":\"cut off")]
    public void Parse_never_throws(string? json)
    {
        var d = GsxDialog.Parse(json);

        Assert.Equal(GsxDialogState.ReadFailed, d.State);
        Assert.Equal("GSX", d.Caption);
        Assert.Equal("", d.Text);
        Assert.Empty(d.Choices);
        Assert.Empty(d.Inputs);
        Assert.Empty(d.Buttons);
    }

    [Fact]
    public void Parse_takes_wrong_typed_fields_as_missing()
    {
        var d = GsxDialog.Parse(
            "{\"present\":true,\"n\":\"abc\",\"caption\":5,\"text\":null,\"choices\":7,\"inputs\":{},"
            + "\"buttons\":[3,null,{\"answer\":\"ok\"},{\"text\":\"No answer name\"}],\"progress\":\"x\",\"plain\":[]}");

        Assert.Equal(GsxDialogState.Readable, d.State);
        Assert.Equal(0, d.Number);
        Assert.Equal("GSX", d.Caption);
        Assert.Equal("", d.Text);
        Assert.Empty(d.Choices);
        Assert.Empty(d.Inputs);
        // A button needs its answer name (it is what goes back to GSX); its label may be empty.
        Assert.Equal(new[] { new GsxDialogButton("ok", "") }, d.Buttons);
        Assert.Null(d.ProgressPercent);
        Assert.Equal("", d.PlainText);
    }

    [Fact]
    public void Parse_drops_a_choice_or_text_field_without_its_number()
    {
        var d = GsxDialog.Parse(
            "{\"present\":true,\"n\":2,\"text\":\"t\",\"choices\":[{\"text\":\"lost\"},{\"index\":3,\"text\":\"kept\",\"selected\":true}],"
            + "\"inputs\":[{\"label\":\"lost\"},{\"index\":1,\"label\":\"kept\"}],\"buttons\":[{\"answer\":\"ok\",\"text\":\"OK\"}]}");

        Assert.Equal(new[] { new GsxDialogChoice(3, "kept", true) }, d.Choices);
        Assert.Equal(0, d.SelectedChoiceIndex);
        Assert.Equal(new[] { new GsxDialogInput(1, "kept", "") }, d.Inputs);
    }

    [Fact]
    public void Parse_tells_no_dialog_from_unreadable()
    {
        Assert.Equal(GsxDialogState.NoDialog, GsxDialog.Parse("{\"present\":false}").State);

        var d = GsxDialog.Parse("{\"present\":true,\"unreadable\":true,\"plain\":\"Hello\",\"html\":\"<div>Hello</div>\"}");
        Assert.Equal(GsxDialogState.Unreadable, d.State);
        Assert.Equal("Hello", d.PlainText);
        Assert.Equal("<div>Hello</div>", d.Html);
        Assert.Empty(d.Buttons);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    [InlineData("null")]
    public void An_empty_caption_is_GSX(string caption)
    {
        var d = GsxDialog.Parse("{\"present\":true,\"n\":3,\"caption\":" + caption + ",\"text\":\"Hi\",\"buttons\":[{\"answer\":\"ok\",\"text\":\"OK\"}]}");

        Assert.Equal("GSX", d.Caption);
    }

    [Fact]
    public void The_message_keeps_its_exact_characters()
    {
        // The answer script compares the message it is handed with the page's, character for
        // character (GDLG-3), so Parse must not trim or re-wrap it.
        var d = GsxDialog.Parse("{\"present\":true,\"n\":3,\"text\":\"  Line one\\r\\n\\tLine two  \",\"buttons\":[{\"answer\":\"ok\",\"text\":\"OK\"}]}");

        Assert.Equal("  Line one\r\n\tLine two  ", d.Text);
    }
}
