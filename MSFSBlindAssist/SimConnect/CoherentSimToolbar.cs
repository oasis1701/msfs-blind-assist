using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// The sim's toolbar page, called one-shot: each call evaluates
    /// <c>coherent-sim-toolbar-agent.js</c> afresh with one method call after it, and closes its
    /// socket. Calls run one at a time under one lock, so the page never sees two sockets of ours.
    ///
    /// The toolbar page is a <c>Global/Panel.html</c> page like every open panel's, and the sim
    /// translates its title, so it is found by asking each such page its panel ID
    /// (<c>identify()</c>) until one answers <see cref="ToolbarPanelId"/>. The id found is kept, and
    /// dropped when a call to it comes back empty or the page list no longer holds it. The page a
    /// panel reader holds (<c>heldPageId</c>) is never asked: Coherent takes one inspector socket per page.
    /// </summary>
    internal sealed class CoherentSimToolbar : ISimToolbar
    {
        internal const string ToolbarPanelId = "PANEL_TOOLBAR_REWORKED";

        private const string ScriptFile = "coherent-sim-toolbar-agent.js";

        private readonly Func<CancellationToken, Task<string?>> _getPageList;
        private readonly Func<int, string, CancellationToken, Task<string>> _evalOnPage;
        private readonly Func<string?> _loadScript;
        private readonly SemaphoreSlim _callLock = new(1, 1);

        // Read and written only under _callLock.
        private string? _script;
        private int? _toolbarPageId;
        private bool _scriptMissingLogged;

        public CoherentSimToolbar()
            : this(ct => CoherentEvalClient.GetPageListAsync(ct),
                   (id, js, ct) => CoherentEvalClient.EvalByPageIdAsync(id, js, ct),
                   LoadScriptFromResources)
        {
        }

        internal CoherentSimToolbar(Func<CancellationToken, Task<string?>> getPageList,
            Func<int, string, CancellationToken, Task<string>> evalOnPage, Func<string?> loadScript)
        {
            _getPageList = getPageList;
            _evalOnPage = evalOnPage;
            _loadScript = loadScript;
        }

        public async Task<IReadOnlyList<SimPanelInfo>?> ListAsync(int? heldPageId, CancellationToken ct)
        {
            // The IDs go over as ONE array argument: a string[] handed to params object?[] spreads.
            string? answer = await CallAsync("list", new object?[] { CoherentSimToolbarClient.PanelIds }, heldPageId, ct);
            return answer == null ? null : ParseList(answer);
        }

        public async Task<bool> ToggleAsync(string panelId, int? heldPageId, CancellationToken ct)
        {
            string? answer = await CallAsync("toggle", new object?[] { panelId }, heldPageId, ct);
            if (string.IsNullOrEmpty(answer)) return false;
            try
            {
                using var doc = JsonDocument.Parse(answer);
                return doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
            }
            catch (JsonException) { return false; }
        }

        /// <summary>
        /// Reads the page list only, never evaluates a page. Of two pages with the title, the
        /// highest id (the newest). Null while the toolbar page is not yet known: without it the
        /// toolbar's own page cannot be told from a panel's. <paramref name="ignorePageId"/> is
        /// never the answer: a closed panel's page stays listed for a while under the same title.
        /// </summary>
        public async Task<int?> FindPanelPageAsync(string shownName, int? ignorePageId, CancellationToken ct)
        {
            await _callLock.WaitAsync(ct);
            try
            {
                if (_toolbarPageId is not int toolbar) return null;
                string? list = await _getPageList(ct);
                var pages = list == null ? null : SimToolbarPageList.PanelPages(list);
                if (pages == null) return null;
                int? newest = null;
                foreach (var page in pages)
                {
                    if (page.Id == toolbar || page.Id == ignorePageId) continue;
                    if (!string.Equals(page.Title, shownName, StringComparison.Ordinal)) continue;
                    if (newest == null || page.Id > newest) newest = page.Id;
                }
                return newest;
            }
            finally { _callLock.Release(); }
        }

        /// <summary>
        /// One call on the toolbar page: the script's answer, or null when the toolbar page was not
        /// reached (no script, no page list, no toolbar page, or an empty answer, which drops the id).
        /// </summary>
        private async Task<string?> CallAsync(string method, object?[] args, int? heldPageId, CancellationToken ct)
        {
            await _callLock.WaitAsync(ct);
            try
            {
                string? script = Script();
                if (script == null) return null;

                string? list = await _getPageList(ct);
                var pages = list == null ? null : SimToolbarPageList.PanelPages(list);
                if (pages == null) return null;

                if (_toolbarPageId is int known && (known == heldPageId || !pages.Any(p => p.Id == known)))
                    _toolbarPageId = null;
                _toolbarPageId ??= await FindToolbarPageAsync(script, pages, heldPageId, ct);
                if (_toolbarPageId is not int toolbar) return null;

                string answer = await _evalOnPage(toolbar, BuildCall(script, method, args), ct);
                if (answer.Length == 0)
                {
                    Log.Debug("SimToolbar", $"The toolbar page {toolbar} gave no answer to {method}; it is looked for again on the next call.");
                    _toolbarPageId = null;
                    return null;
                }
                return answer;
            }
            finally { _callLock.Release(); }
        }

        private async Task<int?> FindToolbarPageAsync(string script, IReadOnlyList<SimPanelPage> pages, int? heldPageId, CancellationToken ct)
        {
            string identify = BuildCall(script, "identify");
            foreach (var page in pages)
            {
                if (page.Id == heldPageId) continue;
                string answer = await _evalOnPage(page.Id, identify, ct);
                if (ReadPanelId(answer) == ToolbarPanelId)
                {
                    Log.Debug("SimToolbar", $"The toolbar is page {page.Id}.");
                    return page.Id;
                }
            }
            return null;
        }

        private static string? ReadPanelId(string answer)
        {
            if (string.IsNullOrEmpty(answer)) return null;
            try
            {
                using var doc = JsonDocument.Parse(answer);
                return doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("panelId", out var id) && id.ValueKind == JsonValueKind.String
                    ? id.GetString() : null;
            }
            catch (JsonException) { return null; }
        }

        private string? Script()
        {
            if (_script != null) return _script;
            string? loaded = _loadScript();
            if (string.IsNullOrEmpty(loaded))
            {
                if (!_scriptMissingLogged) Log.Warn("SimToolbar", $"The toolbar script {ScriptFile} is missing or empty.");
                _scriptMissingLogged = true;
                return null;
            }
            return _script = loaded;
        }

        private static string? LoadScriptFromResources()
        {
            try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", ScriptFile)); }
            catch (Exception ex)
            {
                Log.Warn("SimToolbar", $"Could not read {ScriptFile}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// The script, then one call of its method. Each argument is written as a JSON literal, so a
        /// quote or a backslash in it cannot end the call. Hand an array over as ONE argument
        /// (cast it to object): a string[] passed to params spreads into one argument per element.
        /// </summary>
        internal static string BuildCall(string script, string method, params object?[] args)
        {
            var sb = new StringBuilder(script).Append("\n;__MSFSBA_SIM_TOOLBAR.").Append(method).Append('(');
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonSerializer.Serialize(args[i]));
            }
            return sb.Append(')').ToString();
        }

        /// <summary>The panels of a <c>list</c> answer; null unless it reads <c>"ok":true</c> with a panel array.</summary>
        internal static IReadOnlyList<SimPanelInfo>? ParseList(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True
                    || !root.TryGetProperty("panels", out var panels) || panels.ValueKind != JsonValueKind.Array)
                    return null;
                var result = new List<SimPanelInfo>();
                foreach (var p in panels.EnumerateArray())
                {
                    if (p.ValueKind != JsonValueKind.Object) continue;
                    string id = Str(p, "id");
                    if (id.Length == 0) continue;
                    result.Add(new SimPanelInfo(id, Str(p, "name"), Str(p, "state")));
                }
                return result;
            }
            catch (JsonException) { return null; }
        }

        private static string Str(JsonElement obj, string name) =>
            obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }
}
