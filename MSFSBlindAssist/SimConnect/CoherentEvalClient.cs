using System;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// One-shot Coherent GT remote-debugger eval: resolve a cockpit view by title needle,
    /// evaluate a JS expression in it, and return the string result. For lightweight,
    /// on-demand reads of a view no persistent client holds — e.g. the A32NX DCDU window, or
    /// the A32NX D / Shift+D flight-info readout before the MCDU window has ever been opened
    /// (after that the MCDU service owns the view and the readout rides its socket, unless its
    /// Coherent client could not load its agent and so owns nothing). Connect →
    /// eval → close each call; no persistent socket, no injected agent, no lifecycle to manage.
    /// Returns "" on any failure (caller decides the spoken fallback), and at once for a view a
    /// persistent client has claimed (<see cref="CoherentViewOwnership"/>): Coherent GT accepts
    /// one inspector socket per view. Same transport coherent-eval.ps1 uses.
    /// </summary>
    public static class CoherentEvalClient
    {
        private const string DebuggerBase = "http://127.0.0.1:19999";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

        public static Task<string> EvalAsync(string titleNeedle, string js, CancellationToken ct = default) =>
            EvalCoreAsync(titleNeedle, list => ResolvePageId(list, titleNeedle), js, emptyOnThrown: false, ct);

        /// <summary>
        /// The same one-shot eval for a page found by a needle in its URL instead of its title:
        /// for pages whose title names nothing (every GSX window is titled "GSX"). Also returns
        /// "" when the script threw, so a caller never parses an error text as its result.
        /// </summary>
        public static Task<string> EvalByUrlAsync(string urlNeedle, string js, CancellationToken ct = default) =>
            EvalCoreAsync(urlNeedle, list => ResolvePageIdByUrl(list, urlNeedle), js, emptyOnThrown: true, ct);

        /// <summary>
        /// <see cref="EvalByUrlAsync(string, string, CancellationToken)"/> for a caller that has
        /// to tell "never reached the page" from "reached it and no reply came back":
        /// <paramref name="onSent"/> runs once the expression has gone out on the socket. A ""
        /// after that does not say the script did not run.
        /// </summary>
        public static Task<string> EvalByUrlAsync(string urlNeedle, string js, Action onSent, CancellationToken ct = default) =>
            EvalCoreAsync(urlNeedle, list => ResolvePageIdByUrl(list, urlNeedle), js, emptyOnThrown: true, ct, onSent);

        /// <summary>
        /// Whether the sim lists a page whose URL contains the needle: one HTTP GET, no socket.
        /// Null when that cannot be told (the debugger did not answer, or not with a page list).
        /// </summary>
        public static async Task<bool?> IsPageListedByUrlAsync(string urlNeedle, CancellationToken ct = default)
        {
            try
            {
                return IsListedByUrl(await Http.GetStringAsync($"{DebuggerBase}/pagelist.json", ct), urlNeedle);
            }
            catch { return null; }
        }

        /// <summary>The debugger's page list as it came; null when it could not be fetched.</summary>
        public static async Task<string?> GetPageListAsync(CancellationToken ct = default)
        {
            try { return await Http.GetStringAsync($"{DebuggerBase}/pagelist.json", ct); }
            catch { return null; }
        }

        /// <summary>
        /// The same one-shot eval for a page known by its id (the sim's toolbar page, whose title
        /// it translates and whose URL every panel page shares). "" on any failure, when the
        /// script threw, and when the page list no longer holds the id. The ownership key is
        /// "page:" + id, so it never meets a client's title needle.
        /// </summary>
        public static Task<string> EvalByPageIdAsync(int pageId, string js, CancellationToken ct = default) =>
            EvalByPageIdAsync(DebuggerBase, pageId, js, PageTakenWaitMs, ct);

        /// <summary>
        /// How long <see cref="EvalByPageIdAsync(int, string, CancellationToken)"/> waits for a page another program is
        /// asking. Measured 2026-12-25: a traffic sound program held the toolbar page for up to 5 s at a time, half of
        /// all the time, and the sim resets a second connection to a page at once.
        /// </summary>
        internal const int PageTakenWaitMs = 8000;

        // The script goes out only after the page answered a harmless question on the same socket, so a try that found the
        // page taken has sent nothing and may be made again: a toolbar press must never reach the sim twice.
        internal static async Task<string> EvalByPageIdAsync(string debuggerBase, int pageId, string js, int takenWaitMs, CancellationToken ct)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                bool taken = false;
                string answer = await EvalCoreAsync("page:" + pageId, list => ContainsPageId(list, pageId) ? pageId : -1, js,
                    emptyOnThrown: true, ct, onTaken: () => taken = true, debuggerBase: debuggerBase);
                if (!taken || ct.IsCancellationRequested || clock.ElapsedMilliseconds >= takenWaitMs) return answer;
                try { await Task.Delay(250, ct); }
                catch (OperationCanceledException) { return ""; }
            }
        }

        /// <summary>Whether the page list holds a page with this id (a number or a string); false for an unreadable list.</summary>
        internal static bool ContainsPageId(string pagelistJson, int pageId)
        {
            try
            {
                using var doc = JsonDocument.Parse(pagelistJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return false;
                foreach (var view in doc.RootElement.EnumerateArray())
                {
                    if (view.ValueKind != JsonValueKind.Object || !view.TryGetProperty("id", out var idEl)) continue;
                    if (idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt32(out var id) && id == pageId) return true;
                    if (idEl.ValueKind == JsonValueKind.String
                        && int.TryParse(idEl.GetString(), System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out var n) && n == pageId) return true;
                }
                return false;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { return false; }
        }

        private static async Task<string> EvalCoreAsync(
            string ownershipKey, Func<string, int> resolvePageId, string js, bool emptyOnThrown, CancellationToken ct,
            Action? onSent = null, Action? onTaken = null, string debuggerBase = DebuggerBase)
        {
            // Never a second socket on a view a persistent client owns; while this one runs, the
            // owner-to-be waits for it instead of connecting on top of it.
            using var oneShot = CoherentViewOwnership.TryEnterOneShot(ownershipKey);
            if (oneShot == null) return "";

            int pageId;
            try
            {
                string list = await Http.GetStringAsync($"{debuggerBase}/pagelist.json", ct);
                pageId = resolvePageId(list);
            }
            catch { return ""; }
            if (pageId < 0) return "";

            using var ws = new ClientWebSocket();
            try
            {
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(4000);
                    await ws.ConnectAsync(new Uri($"{debuggerBase.Replace("http:", "ws:")}/devtools/inspector/{pageId}"), connectCts.Token);
                }

                if (onTaken != null && await AskAsync(ws, 0, "1", null, ct) == null) { onTaken(); return ""; }
                return await AskAsync(ws, 1, js, onSent, ct) is JsonElement reply ? ExtractValue(reply, emptyOnThrown) : "";
            }
            catch (WebSocketException) { onTaken?.Invoke(); return ""; }   // only the connect, or the question before the script
            catch { return ""; }
            finally { await CloseBoundedAsync(ws); }
        }

        // One expression and its answer, the whole message; null when the socket ended without one.
        private static async Task<JsonElement?> AskAsync(ClientWebSocket ws, int id, string js, Action? onSent, CancellationToken ct)
        {
            try
            {
                string msg = JsonSerializer.Serialize(new
                {
                    id,
                    method = "Runtime.evaluate",
                    @params = new { expression = js, returnByValue = true, awaitPromise = true }
                });
                await ws.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, true, ct);
                onSent?.Invoke();

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(5000);
                var buf = new byte[131072];
                // Accumulate raw bytes and decode once at EndOfMessage — decoding each read
                // separately corrupts a multibyte UTF-8 char split across the read boundary
                // (same fix as the sibling Coherent clients).
                var ms = new System.IO.MemoryStream();
                // Skip CDP event notifications; return the frame whose id matches our request.
                for (int i = 0; i < 60; i++)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), readCts.Token);
                        if (res.MessageType == WebSocketMessageType.Close) return null;
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    try
                    {
                        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                        if (doc.RootElement.TryGetProperty("id", out var idEl)
                            && idEl.ValueKind == JsonValueKind.Number && idEl.GetInt32() == id)
                            return doc.RootElement.Clone();
                    }
                    catch { /* not a JSON message we care about */ }
                }
                return null;
            }
            catch (WebSocketException) { return null; }
        }

        /// <summary>How long a one-shot waits for the sim to answer its socket's close.</summary>
        internal const int CloseTimeoutMs = 1000;

        /// <summary>
        /// Closes a one-shot's socket and never waits longer than <paramref name="timeoutMs"/> for
        /// it: the close is a handshake the sim has to answer, and a sim that has stopped
        /// answering would otherwise hold the caller, and every lock the caller holds, for good.
        /// A close that does not finish in time is aborted. Never throws.
        /// </summary>
        internal static async Task CloseBoundedAsync(WebSocket ws, int timeoutMs = CloseTimeoutMs)
        {
            try
            {
                if (ws.State != WebSocketState.Open) return;
                using var cts = new CancellationTokenSource(timeoutMs);
                // WaitAsync as well as the token: the wait must end even for a socket that does
                // not act on its token.
                await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", cts.Token).WaitAsync(cts.Token);
            }
            catch
            {
                try { ws.Abort(); }
                catch { }
            }
        }

        private static int ResolvePageId(string pagelistJson, string titleNeedle)
        {
            using var doc = JsonDocument.Parse(pagelistJson);
            foreach (var view in doc.RootElement.EnumerateArray())
            {
                if (!view.TryGetProperty("title", out var t)) continue;
                if ((t.GetString() ?? "").IndexOf(titleNeedle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (view.TryGetProperty("id", out var idEl))
                {
                    if (idEl.ValueKind == JsonValueKind.Number) return idEl.GetInt32();
                    if (int.TryParse(idEl.GetString(), out var n)) return n;
                }
            }
            return -1;
        }

        /// <summary>
        /// The id of the page whose URL contains the needle (ignoring case), -1 when none does.
        /// Of several, the highest id: the simulator numbers its pages upward, so that is the
        /// newest. GSX gives every dialog a page of its own, and should the one it is taking
        /// down still be listed beside the next dialog's, the next dialog's is the one to read.
        /// Two such pages listed together have not been seen; this is a precaution.
        /// </summary>
        internal static int ResolvePageIdByUrl(string pagelistJson, string urlNeedle)
        {
            using var doc = JsonDocument.Parse(pagelistJson);
            int newest = -1;
            foreach (var view in doc.RootElement.EnumerateArray())
            {
                if (view.ValueKind != JsonValueKind.Object) continue;
                if (!view.TryGetProperty("url", out var u) || u.ValueKind != JsonValueKind.String) continue;
                if ((u.GetString() ?? "").IndexOf(urlNeedle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (view.TryGetProperty("id", out var idEl))
                {
                    if (idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt32(out var id)) newest = Math.Max(newest, id);
                    else if (idEl.ValueKind == JsonValueKind.String
                        && int.TryParse(idEl.GetString(), System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out var n)) newest = Math.Max(newest, n);
                }
            }
            return newest;
        }

        /// <summary>
        /// True or false for a page list that could be read; null for anything else. "Not listed"
        /// and "could not tell" are different answers: a caller that closes a window on the first
        /// must not do so on the second.
        /// </summary>
        internal static bool? IsListedByUrl(string pagelistJson, string urlNeedle)
        {
            try { return ResolvePageIdByUrl(pagelistJson, urlNeedle) >= 0; }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException) { return null; }
        }

        internal static string ExtractValue(JsonElement root, bool emptyOnThrown = false)
        {
            // {"id":1,"result":{"result":{"type":"string","value":"..."},"wasThrown":false}}
            // Measured 2026-12-08: a script that threw comes back with result.wasThrown = true
            // and its error text as the value (this debugger sends no exceptionDetails).
            if (!root.TryGetProperty("result", out var outer) || outer.ValueKind != JsonValueKind.Object) return "";
            if (emptyOnThrown
                && ((outer.TryGetProperty("wasThrown", out var thrown) && thrown.ValueKind == JsonValueKind.True)
                    || outer.TryGetProperty("exceptionDetails", out _)))
                return "";
            if (outer.TryGetProperty("result", out var inner)
                && inner.ValueKind == JsonValueKind.Object
                && inner.TryGetProperty("value", out var val))
                return val.ValueKind == JsonValueKind.String ? (val.GetString() ?? "") : val.ToString();
            return "";
        }
    }
}
