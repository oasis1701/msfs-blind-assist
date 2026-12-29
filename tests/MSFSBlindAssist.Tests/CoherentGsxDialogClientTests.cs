using System.Net.WebSockets;
using System.Text.Json;
using MSFSBlindAssist.Services.Gsx.Dialogs;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The pure parts of the one-shot client for GSX's dialog page: finding the page in the sim's
/// page list by its URL, building the expressions evaluated in it, and reading the answer
/// script's verdict. The socket itself is sim-facing and has no unit test, except for how long
/// its close may take.
/// </summary>
public class CoherentGsxDialogClientTests
{
    private const string Needle = CoherentGsxDialogClient.PageUrlNeedle;
    private const string Agent = "// agent\n(function () { window.__MSFSBA_GSX_DIALOG = {}; })();\n// trailing comment";

    // The Unicode line and paragraph separators (code points 0x2028 and 0x2029) end a line in
    // JavaScript source, and in C# source too, so they are built here instead of typed.
    private static readonly string LineSeparator = ((char)0x2028).ToString();
    private static readonly string ParagraphSeparator = ((char)0x2029).ToString();

    // Shape measured 2026-12-08: keys id, inspectorUrl, title, url. Every GSX window is titled "GSX".
    private static string PageList(bool withDialog, string idJson = "39") =>
        "[{\"id\":12,\"inspectorUrl\":\"/inspector.html?page=12\",\"title\":\"GSX\",\"url\":\"coui://html_ui/ingamePanels/FSDT_GSX_Windows/FSDT_GSX_Map.html\"},"
        + "{\"id\":7,\"title\":\"No url here\"},"
        + "{\"id\":8,\"title\":\"Odd url\",\"url\":17}"
        + (withDialog
            ? ",{\"id\":" + idJson + ",\"inspectorUrl\":\"/inspector.html?page=39\",\"title\":\"GSX\",\"url\":\"coui://html_ui/InGamePanels/FSDT_GSX_Windows/fsdt_gsx_dialog.HTML\"}"
            : "")
        + "]";

    [Fact]
    public void ResolvePageIdByUrl_finds_the_dialog_page_among_other_GSX_pages()
    {
        Assert.Equal(39, CoherentEvalClient.ResolvePageIdByUrl(PageList(withDialog: true), Needle));
        Assert.Equal(-1, CoherentEvalClient.ResolvePageIdByUrl(PageList(withDialog: false), Needle));
        Assert.Equal(39, CoherentEvalClient.ResolvePageIdByUrl(PageList(withDialog: true, idJson: "\"39\""), Needle));
        Assert.Equal(-1, CoherentEvalClient.ResolvePageIdByUrl("[]", Needle));
    }

    [Theory]
    // Every dialog gets a page of its own, with a higher id than the one before. Should the
    // page GSX is taking down still be listed beside the next dialog's, the newer one is read.
    [InlineData("52", "53", 53)]
    [InlineData("53", "52", 53)]
    [InlineData("\"52\"", "53", 53)]
    [InlineData("53", "null", 53)]
    public void ResolvePageIdByUrl_takes_the_newest_of_two_dialog_pages(string firstId, string secondId, int expected)
    {
        string list = "[{\"id\":" + firstId + ",\"title\":\"GSX\",\"url\":\"coui://html_ui/InGamePanels/FSDT_GSX_Windows/FSDT_GSX_Dialog.html\"},"
            + "{\"id\":99,\"title\":\"GSX\",\"url\":\"coui://html_ui/ingamePanels/FSDT_GSX_Windows/FSDT_GSX_Map.html\"},"
            + "{\"id\":" + secondId + ",\"title\":\"GSX\",\"url\":\"coui://html_ui/InGamePanels/FSDT_GSX_Windows/FSDT_GSX_Dialog.html\"}]";

        Assert.Equal(expected, CoherentEvalClient.ResolvePageIdByUrl(list, Needle));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("\"FSDT_GSX_Dialog.html\"")]
    public void A_page_list_that_cannot_be_read_is_unknown_not_absent(string pagelist)
    {
        // "Not listed" closes the answer window; a garbled list must not (GDLG-7).
        Assert.Null(CoherentEvalClient.IsListedByUrl(pagelist, Needle));
    }

    [Fact]
    public void IsListedByUrl_tells_listed_from_not_listed()
    {
        Assert.True(CoherentEvalClient.IsListedByUrl(PageList(withDialog: true), Needle));
        Assert.False(CoherentEvalClient.IsListedByUrl(PageList(withDialog: false), Needle));
        Assert.False(CoherentEvalClient.IsListedByUrl("[]", Needle));
    }

    [Fact]
    public void BuildReadExpression_ends_with_the_read_call()
    {
        Assert.Equal(Agent + "\n;__MSFSBA_GSX_DIALOG.read()", CoherentGsxDialogClient.BuildReadExpression(Agent));
    }

    [Fact]
    public void BuildAnswerExpression_json_encodes_every_argument()
    {
        string text = "He said \"hi\"\\ \n</script>" + LineSeparator + " '+alert(1)+' ";
        string[] values = ["a'b", "c\"d" + ParagraphSeparator, "", "line\r\nbreak", "ä€"];

        string expr = CoherentGsxDialogClient.BuildAnswerExpression(Agent, 3, text, "ok", null, values);

        Assert.StartsWith(Agent + "\n;__MSFSBA_GSX_DIALOG.answer(", expr);
        Assert.EndsWith(")", expr);
        string call = expr[(Agent.Length + 1)..];
        Assert.DoesNotContain("\n", call);
        Assert.DoesNotContain("\r", call);
        Assert.DoesNotContain(LineSeparator, call);
        Assert.DoesNotContain(ParagraphSeparator, call);
        // Nothing of the pilot's text can end the string it travels in.
        Assert.DoesNotContain("'+alert", call);
        Assert.DoesNotContain("</script>", call);

        // The argument list is JSON: read back, it is exactly what went in.
        string args = call[";__MSFSBA_GSX_DIALOG.answer(".Length..^1];
        using var doc = JsonDocument.Parse("[" + args + "]");
        var a = doc.RootElement;
        Assert.Equal(5, a.GetArrayLength());
        Assert.Equal(3, a[0].GetInt32());
        Assert.Equal(text, a[1].GetString());
        Assert.Equal("ok", a[2].GetString());
        Assert.Equal(JsonValueKind.Null, a[3].ValueKind);
        Assert.Equal(values, a[4].EnumerateArray().Select(v => v.GetString()).ToArray());
    }

    [Fact]
    public void BuildAnswerExpression_writes_null_for_a_skipped_text()
    {
        string expr = CoherentGsxDialogClient.BuildAnswerExpression(Agent, 7, null, "cancel", 2, []);

        Assert.EndsWith("\n;__MSFSBA_GSX_DIALOG.answer(7, null, \"cancel\", 2, [])", expr);
    }

    [Theory]
    [InlineData("{\"ok\":true,\"route\":\"_answer\"}", GsxDialogAnswerResult.Ok)]
    [InlineData("{\"ok\":true,\"route\":\"mousedown\"}", GsxDialogAnswerResult.Ok)]
    [InlineData("{\"ok\":false,\"why\":\"gone\"}", GsxDialogAnswerResult.Gone)]
    [InlineData("{\"ok\":false,\"why\":\"changed\"}", GsxDialogAnswerResult.Changed)]
    [InlineData("{\"ok\":false,\"why\":\"no-button\"}", GsxDialogAnswerResult.Failed)]
    [InlineData("{\"ok\":false,\"why\":\"error\",\"detail\":\"bus down\"}", GsxDialogAnswerResult.Failed)]
    [InlineData("{\"ok\":\"true\"}", GsxDialogAnswerResult.Failed)]
    [InlineData("{\"why\":7}", GsxDialogAnswerResult.Failed)]
    [InlineData("[]", GsxDialogAnswerResult.Failed)]
    [InlineData("", GsxDialogAnswerResult.Failed)]
    [InlineData("x", GsxDialogAnswerResult.Failed)]
    [InlineData(null, GsxDialogAnswerResult.Failed)]
    public void ParseAnswerResult_maps_every_outcome(string? json, GsxDialogAnswerResult expected)
    {
        Assert.Equal(expected, CoherentGsxDialogClient.ParseAnswerResult(json));
    }

    [Theory]
    // Measured 2026-12-08: the sim's debugger reports a thrown script as result.wasThrown, not
    // as exceptionDetails. A thrown script's "value" is its error text and must not be parsed.
    [InlineData("{\"result\":{\"result\":{\"type\":\"string\",\"value\":\"{\\\"present\\\":false}\"},\"wasThrown\":false},\"id\":1}", true, "{\"present\":false}")]
    [InlineData("{\"result\":{\"result\":{\"type\":\"object\",\"value\":\"ReferenceError: x\"},\"wasThrown\":true},\"id\":1}", true, "")]
    [InlineData("{\"result\":{\"result\":{\"type\":\"object\",\"value\":\"ReferenceError: x\"},\"wasThrown\":true},\"id\":1}", false, "ReferenceError: x")]
    [InlineData("{\"result\":{\"result\":{\"type\":\"string\",\"value\":\"ok\"},\"exceptionDetails\":{\"text\":\"Uncaught\"}},\"id\":1}", true, "")]
    [InlineData("{\"error\":{\"message\":\"no such page\"},\"id\":1}", true, "")]
    public void A_thrown_script_reads_as_empty_when_asked(string reply, bool emptyOnThrown, string expected)
    {
        using var doc = JsonDocument.Parse(reply);

        Assert.Equal(expected, CoherentEvalClient.ExtractValue(doc.RootElement, emptyOnThrown));
    }

    [Fact]
    public async Task A_read_the_sim_never_answers_gives_up_after_its_own_short_timeout()
    {
        // Measured 2026-12-09: a read started while GSX takes its dialog page down (0.2 to 0.4 s
        // after an answer) hangs. With the one-shot's own 5 s reply timeout the answer window
        // stayed up for six seconds after an answer that had worked (GDLG-9).
        CancellationToken seen = default;
        int calls = 0;
        var client = new CoherentGsxDialogClient(async (_, _, token) =>
        {
            seen = token;
            if (++calls == 1) await Task.Delay(Timeout.Infinite, token);
            return "{\"present\":false}";
        })
        { ReadTimeoutMs = 50 };

        string hung = await client.ReadAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("", hung);
        Assert.True(seen.IsCancellationRequested);
        // And the next read is not locked out.
        Assert.Equal("{\"present\":false}", await client.ReadAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task A_read_stopped_by_its_caller_is_not_mistaken_for_a_timeout()
    {
        using var caller = new CancellationTokenSource();
        var client = new CoherentGsxDialogClient(async (_, _, token) =>
        {
            caller.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            return "";
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ReadAsync(caller.Token).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task An_answer_is_not_cut_short_by_the_read_timeout()
    {
        // An answer stopped half way may or may not have reached GSX. It keeps the watcher's own,
        // longer limit (GsxDialogWatcher.AnswerTimeoutMs).
        var client = new CoherentGsxDialogClient(async (_, _, token) =>
        {
            await Task.Delay(300, token);
            return "{\"ok\":true,\"route\":\"_answer\"}";
        })
        { ReadTimeoutMs = 20 };

        var result = await client.AnswerAsync(1, "Go?", "ok", null, [], CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(GsxDialogAnswerResult.Ok, result);
    }

    [Fact]
    public async Task An_answer_that_went_out_and_got_no_reply_is_unknown_not_failed()
    {
        // GSX's page may have run it all the same: the pilot must not be told it failed.
        var client = new CoherentGsxDialogClient(
            (_, _, _) => Task.FromResult(""),
            (_, _, onSent, _) => { onSent(); return Task.FromResult(""); });

        Assert.Equal(GsxDialogAnswerResult.Unknown, await client.AnswerAsync(1, "Go?", "ok", null, [], CancellationToken.None));
    }

    [Fact]
    public async Task An_answer_that_never_went_out_is_failed()
    {
        var client = new CoherentGsxDialogClient(
            (_, _, _) => Task.FromResult(""),
            (_, _, _, _) => Task.FromResult(""));

        Assert.Equal(GsxDialogAnswerResult.Failed, await client.AnswerAsync(1, "Go?", "ok", null, [], CancellationToken.None));
    }

    [Fact]
    public async Task An_answer_the_page_refused_is_what_the_page_said()
    {
        var client = new CoherentGsxDialogClient(
            (_, _, _) => Task.FromResult(""),
            (_, _, onSent, _) => { onSent(); return Task.FromResult("{\"ok\":false,\"why\":\"changed\"}"); });

        Assert.Equal(GsxDialogAnswerResult.Changed, await client.AnswerAsync(1, "Go?", "ok", null, [], CancellationToken.None));
    }

    [Fact]
    public void A_read_may_take_far_less_than_the_one_shots_own_reply_timeout()
    {
        Assert.InRange(new CoherentGsxDialogClient().ReadTimeoutMs, 500, 2000);
    }

    // A debugger socket as the one-shot's last step sees it. With answers = false it is a
    // simulator that stopped answering: the close handshake never completes, whatever the token.
    private sealed class FakeSocket(bool answers, WebSocketState state = WebSocketState.Open) : WebSocket
    {
        private WebSocketState _state = state;
        public int CloseCalls;
        public bool Aborted;

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public override void Abort()
        {
            Aborted = true;
            _state = WebSocketState.Aborted;
        }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            CloseCalls++;
            if (!answers) return new TaskCompletionSource().Task;
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public override void Dispose() { }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Closing_a_socket_the_sim_never_answers_gives_up_and_aborts_it()
    {
        // An unbounded close would hold the one-shot, the lock around it and the pilot's answer
        // for as long as the simulator stays silent.
        var socket = new FakeSocket(answers: false);

        await CoherentEvalClient.CloseBoundedAsync(socket, timeoutMs: 50).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, socket.CloseCalls);
        Assert.True(socket.Aborted);
    }

    [Fact]
    public async Task A_socket_that_closes_in_time_is_not_aborted()
    {
        var socket = new FakeSocket(answers: true);

        await CoherentEvalClient.CloseBoundedAsync(socket, timeoutMs: 5000).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, socket.CloseCalls);
        Assert.False(socket.Aborted);
    }

    [Fact]
    public async Task A_socket_that_is_no_longer_open_is_left_alone()
    {
        var socket = new FakeSocket(answers: false, WebSocketState.Closed);

        await CoherentEvalClient.CloseBoundedAsync(socket, timeoutMs: 50).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(0, socket.CloseCalls);
        Assert.False(socket.Aborted);
    }
}
