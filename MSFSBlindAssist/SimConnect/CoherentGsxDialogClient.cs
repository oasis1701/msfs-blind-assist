using System.Text.Json;
using MSFSBlindAssist.Services.Gsx.Dialogs;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// Reads and answers the dialogs GSX shows for an airport or aircraft profile (messageBox,
/// inputBox, choiceBox, progressBar). GSX draws them in an in-sim panel no screen reader sees,
/// and its Remote API does not publish them, so this goes through the sim's debugger: the page
/// is listed there only while a dialog is open.
///
/// <para>
/// ONE-SHOT ONLY (GDLG-1): every read and every answer connects, evaluates
/// Resources/coherent-gsx-dialog-agent.js and closes. Nothing is installed in the page and no
/// socket is held, so GSX's page is never kept from anything else. The page is found by its URL
/// (<see cref="PageUrlNeedle"/>), never by its title (every GSX window is titled "GSX") or its
/// id (a new one each time).
/// </para>
///
/// <para>
/// The debugger accepts one inspector socket per page (DBG-9) and
/// <see cref="CoherentViewOwnership.TryEnterOneShot"/> does not keep two one-shots apart, so a
/// read and an answer are serialized here: an answer waits for the poll in flight instead of
/// knocking its socket off the page, or being knocked off by the next poll.
/// </para>
/// </summary>
public sealed class CoherentGsxDialogClient : IGsxDialogSource
{
    /// <summary>Part of the dialog page's URL (…/ingamePanels/FSDT_GSX_Windows/FSDT_GSX_Dialog.html).</summary>
    public const string PageUrlNeedle = "FSDT_GSX_Dialog.html";

    private const string AgentFile = "coherent-gsx-dialog-agent.js";
    private const string AgentObject = "__MSFSBA_GSX_DIALOG";

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Func<string, string, CancellationToken, Task<string>> _eval;
    private readonly Func<string, string, Action, CancellationToken, Task<string>> _evalAnswer;
    private string? _agent;
    private bool _agentMissingLogged;

    /// <summary>
    /// How long one READ may take, page list, connection and reply together (GDLG-9). A read
    /// takes a fraction of a second; one started while GSX takes its page down hangs, and the
    /// one-shot's own limits (4 s to connect, 5 s for the reply) would hold the poll, and with
    /// it the answer window, for that long. A read that runs out is a failed read: it says
    /// nothing about the dialog (GDLG-7). An answer does not get this limit: cut short, it may
    /// or may not have reached GSX.
    /// </summary>
    internal int ReadTimeoutMs { get; set; } = 1500;

    public CoherentGsxDialogClient() : this(CoherentEvalClient.EvalByUrlAsync, CoherentEvalClient.EvalByUrlAsync) { }

    /// <param name="eval">(URL needle, expression, token) to the script's result; "" when it failed. Replaced in tests.</param>
    /// <param name="evalAnswer">The same for an answer, with a callback it runs once the expression has gone out. Null: <paramref name="eval"/>, which never says so.</param>
    internal CoherentGsxDialogClient(
        Func<string, string, CancellationToken, Task<string>> eval,
        Func<string, string, Action, CancellationToken, Task<string>>? evalAnswer = null)
    {
        _eval = eval ?? throw new ArgumentNullException(nameof(eval));
        _evalAnswer = evalAnswer ?? ((needle, expression, _, ct) => eval(needle, expression, ct));
    }

    public Task<bool?> IsDialogPagePresentAsync(CancellationToken ct) =>
        CoherentEvalClient.IsPageListedByUrlAsync(PageUrlNeedle, ct);

    public async Task<string> ReadAsync(CancellationToken ct)
    {
        string? agent = LoadAgent();
        if (agent is null) return "";
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // The limit starts once the read has its turn, not while it waits for an answer.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(ReadTimeoutMs);
            try
            {
                return await _eval(PageUrlNeedle, BuildReadExpression(agent), limit.Token).ConfigureAwait(false);
            }
            // The one-shot returns "" when its token ends it; this is for an eval that throws.
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return ""; }
        }
        finally { _oneAtATime.Release(); }
    }

    public async Task<GsxDialogAnswerResult> AnswerAsync(
        int number, string? text, string answer, int? choice, IReadOnlyList<string> values, CancellationToken ct)
    {
        string? agent = LoadAgent();
        if (agent is null) return GsxDialogAnswerResult.Failed;
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string expression = BuildAnswerExpression(agent, number, text, answer, choice, values);
            bool sent = false;
            string reply = await _evalAnswer(PageUrlNeedle, expression, () => sent = true, ct).ConfigureAwait(false);
            // It went out and nothing came back (a simulator that hitched, a socket that
            // dropped): GSX's page may have run it all the same. Never "failed" (GDLG-11).
            if (sent && string.IsNullOrWhiteSpace(reply)) return GsxDialogAnswerResult.Unknown;
            return ParseAnswerResult(reply);
        }
        finally { _oneAtATime.Release(); }
    }

    // The agent defines its object afresh on every evaluation; the call follows on its own line,
    // behind a semicolon, so nothing the agent's text ends with can swallow it.
    internal static string BuildReadExpression(string agent) => agent + "\n;" + AgentObject + ".read()";

    /// <summary>
    /// Every argument is written as JSON, which is also a JavaScript literal: nothing the pilot
    /// typed, and nothing GSX's script put in a message, can end the string it travels in.
    /// </summary>
    internal static string BuildAnswerExpression(
        string agent, int number, string? text, string answer, int? choice, IReadOnlyList<string> values)
    {
        string args = string.Join(", ",
            Js(number), Js(text), Js(answer), Js(choice), Js(values ?? Array.Empty<string>()));
        return agent + "\n;" + AgentObject + ".answer(" + args + ")";
    }

    internal static GsxDialogAnswerResult ParseAnswerResult(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return GsxDialogAnswerResult.Failed;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return GsxDialogAnswerResult.Failed;
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True) return GsxDialogAnswerResult.Ok;
            string why = root.TryGetProperty("why", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() ?? "" : "";
            return why switch
            {
                "gone" => GsxDialogAnswerResult.Gone,
                "changed" => GsxDialogAnswerResult.Changed,
                _ => GsxDialogAnswerResult.Failed,
            };
        }
        catch (JsonException) { return GsxDialogAnswerResult.Failed; }
    }

    // JSON is a JavaScript literal except for the Unicode line and paragraph separators, which
    // end a line in JavaScript source. The default encoder escapes them already (it escapes
    // everything outside ASCII); the replacement keeps that true whatever encoder is in use.
    private static string Js<T>(T value) =>
        JsonSerializer.Serialize(value)
            .Replace(((char)0x2028).ToString(), "\\u2028", StringComparison.Ordinal)
            .Replace(((char)0x2029).ToString(), "\\u2029", StringComparison.Ordinal);

    // Read once, on first use, from the output folder (HS-4: the csproj copies it there). A
    // missing file is retried on the next call and logged once.
    private string? LoadAgent()
    {
        if (_agent is not null) return _agent;
        try
        {
            _agent = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", AgentFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_agentMissingLogged)
            {
                _agentMissingLogged = true;
                Log.Warn("GsxDialog", $"Cannot load {AgentFile}; GSX dialogs cannot be read: {ex.Message}");
            }
        }
        return _agent;
    }
}
