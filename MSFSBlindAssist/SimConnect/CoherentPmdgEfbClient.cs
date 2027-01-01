using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// What a window shows INSTEAD of a page nobody can see (an OIS whose screen is off): one line,
    /// <paramref name="Said"/>, and, when <paramref name="ButtonText"/> is set, one button that runs
    /// <paramref name="Press"/>. See <see cref="IEfbGateSource"/>.
    /// </summary>
    public sealed record EfbGate(string Said, string? ButtonText = null, Action? Press = null);

    /// <summary>
    /// A client whose window can be told to withhold its page. The shell (FbwEfbForm) reads <see cref="Gate"/>;
    /// only a client that implements this is ever gated, and with no gate set (or one answering null) every
    /// window behaves exactly as it did before the gate existed.
    /// </summary>
    public interface IEfbGateSource
    {
        /// <summary>
        /// While this returns a value the page is withheld: the shell shows its <see cref="EfbGate.Said"/> line
        /// and its one button, and nothing of the page is read, pressed or typed. THREADS: asked on the UI thread
        /// (each render, each press, the shell's status tick) AND on the client's poll thread (the loop and
        /// EnqueueCommand), so it must be quick, thread-safe and never block; its answer may change between two
        /// calls, so every caller asks once per decision and keeps that answer. An exception in it counts as
        /// "no gate" and is logged.
        /// </summary>
        Func<EfbGate?>? Gate { get; }

        /// <summary>
        /// A line the shell puts first on the page while the gate is open: where the page is shown when that is not its usual
        /// screen (the A350 OIS on the center lower screen: "On the center lower screen."); null for none. The same threads and
        /// rules as <see cref="Gate"/>; an exception in it counts as no line and is logged.
        /// </summary>
        Func<string?>? Where { get; }
    }

    /// <summary>
    /// Reads (and drives) a Coherent-hosted HTML EFB through the MSFS Coherent GT
    /// debugger — the same no-injection WebKit-Inspector endpoint
    /// (127.0.0.1:19999) the flyPad client uses, resolved to the EFB's own
    /// Coherent view by TITLE. We run an in-page agent script via Runtime.evaluate
    /// inside the view's JS context, where its DOM is directly reachable.
    ///
    /// GENERIC BY PARAMETER, not by aircraft. The transport here — socket
    /// lifecycle, agent (re)install, dirty-gated polling, the force-push contract —
    /// is identical for every such EFB; only three strings and the side probe ever
    /// differ. So aircraft select their EFB through the constructor rather than by
    /// copying this file. What is NOT shared is the AGENT: each EFB's DOM is its
    /// own, so each ships its own <c>coherent-*-efb-agent.js</c> implementing the
    /// same scrape/clickElement/setValue contract.
    ///   • PMDG 737/777 — <see cref="ForPmdg"/>: two "PMDGTablet" views (Captain +
    ///     First Officer), so resolution is SIDE-AWARE — the candidate whose
    ///     in-page getTabletSide() equals the requested side wins.
    ///   • TFDi MD-11 — <see cref="ForMd11"/>: ONE "TFDi_MD11_efb" view, so there
    ///     is no side to probe and the first match is taken.
    ///   • iniBuilds A350 OIS — <see cref="ForA350Ois"/>: two "iniEfbA350" views, told apart by the
    ///     page each loaded ([A350-8]); a page another of these clients holds is never probed
    ///     (<see cref="PageClaims"/>).
    ///   • iniBuilds A350 EFB tablet — <see cref="ForA350Efb"/>: two "iniEfbA350V2_n" views, told apart by the Index each page
    ///     loaded; the agent reports the tablet switched off, which the owner's <see cref="Gate"/> reads (<see cref="PageOff"/>).
    ///   • iniBuilds A350 FAP — <see cref="ForA350Fap"/>: two "iniFAPA350" views showing the same panel,
    ///     so the first match is taken.
    ///
    /// Page ids shift between sim restarts, so the view is resolved BY TITLE every
    /// (re)connect — never hardcoded.
    ///
    /// Implements IMcduBridge so FbwEfbForm can consume it exactly like the
    /// flyPad CoherentEFBClient: it raises the same fbw_efb_connected /
    /// fbw_efb_elements state pushes (deliberately reused — FbwEfbForm hardcodes
    /// those strings) and accepts the same command vocabulary
    /// (get_display_elements / set_element_value / click_display_element),
    /// translating each into an agent call.
    /// </summary>
    public sealed class CoherentPmdgEfbClient : IMcduBridge, IConnectionRefusalSource, IEfbGateSource, IDisposable, ISimPanelLink
    {
        private const string DebuggerBase = "http://127.0.0.1:19999";
        // Background scrape cadence. Kept moderate: a user click forces an immediate
        // re-scrape (the form posts get_display_elements), so this only governs how
        // fast AMBIENT changes (clock, live values) are picked up. 600ms eases the
        // WebSocket/JSON load vs the old 400ms without feeling sluggish, and the form
        // coalesces renders so polls can never pile up overlapping WebView2 updates.
        private const int PollIntervalMs = 600;
        private const int IdleIntervalMs = 1500;
        private const int ReconnectDelayMs = 2000;
        // While the sim keeps refusing the view (COH-1), the window open: each try is an inspector
        // socket and the 58 KB reader, so they are spaced out; with the window hidden none is made.
        private const int RefusedRetryDelayMs = 10000;
        private const int EvalTimeoutMs = 5000;
        private const int ConnectTimeoutMs = 4000;
        // Unit-separator used to join a <select>'s option labels into one state value.
        private const char OptionSeparator = (char)0x1f;

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;
        public event Action<string>? Error;

        /// <summary>Title substring identifying this EFB's Coherent view.</summary>
        private readonly string _titleNeedle;

        /// <summary>Agent script filename under Resources\.</summary>
        private readonly string _agentFile;

        /// <summary>
        /// The agent's window global (e.g. "__MSFSBA_PMDG_EFB"). Its install marker is
        /// "&lt;global-without-underscores&gt;_INSTALLED", which the agent echoes on injection.
        /// </summary>
        private readonly string _agentGlobal;

        /// <summary>The agent's install marker — what a successful injection returns.</summary>
        private readonly string _installMarker;

        /// <summary>
        /// Which tablet to resolve when a view title matches more than one physical device.
        /// NULL means "this EFB has exactly one view" — take the first match and skip the side
        /// probe entirely (probing would open a second inspector socket for nothing, and Coherent
        /// allows only one per page).
        /// </summary>
        private readonly string? _side;

        /// <summary>
        /// The expression a candidate view answers with its side, compared with <see cref="_side"/>: the PMDG
        /// tablet's own getTabletSide(), the A350 OIS's loaded page (ini-efb-a350-cpt or -fo).
        /// </summary>
        private readonly string _sideProbe;

        private const string PmdgSideProbe = "(typeof getTabletSide==='function')?getTabletSide():''";

        /// <summary>The A350 OIS's side probe: the page the view loaded, "CPT" or "FO", and "" for a page that is no OIS ([A350-8]).
        /// tools/a350-ois-test/probes.test.js reads this constant and runs it on an OIS page.</summary>
        internal const string A350OisSideProbe = "((document.documentElement.innerHTML.match(/ini-efb-a350-(cpt|fo)/)||['',''])[1]).toUpperCase()";

        /// <summary>The A350 EFB tablet's side probe: the Index its page loaded (the instrument element's url ends
        /// ini-efb-a350-v2.html?Index=1 on the captain's tablet, =2 on the first officer's), "" for a page that is no tablet, the OIS's
        /// included. tools/a350-ois-test/probes.test.js reads this constant and runs it on tablet and OIS pages.</summary>
        internal const string A350EfbSideProbe = "(function(){var e=document.querySelector('ini-efb-a350-v2'),m=e&&/[?&]Index=([0-9]+)/.exec(e.getAttribute('url')||'');return m?m[1]:'';})()";

        /// <summary>
        /// The one page this client holds, by id (<see cref="ForSimPanel"/>); null resolves the view
        /// by <see cref="_titleNeedle"/>.
        /// </summary>
        private readonly int? _pageId;

        private readonly SynchronizationContext? _syncContext;
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(4) };
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();

        private CancellationTokenSource? _cts;
        private ClientWebSocket? _ws;
        private string _agentJs = "";
        private int _msgId;
        private volatile bool _connected;
        private volatile bool _agentInstalled;
        private volatile bool _active = true;
        private DateTime _lastGoodScrapeUtc = DateTime.MinValue;
        private bool _connectedPushSent;
        private string _lastElementsHash = "";
        // Set whenever _lastElementsHash is reset for the SetActive(true)/get_display_elements
        // force-refresh contract, so a reactivation still fills the form in promptly even when
        // PollOnce's dirty-gate short-circuit (result.unchanged) fires before the hash check ever
        // runs. Cleared once the forced push has actually happened (from cache or a full scrape).
        private bool _forceNextPush = true;
        // The last Dictionary<string,string> payload raised as "fbw_efb_elements" — by definition
        // still current whenever the agent reports unchanged:true, so a forced re-push can reuse it
        // without needing a full scrape.
        private Dictionary<string, string>? _lastElementsData;
        private bool _disposed;
        // Counts connections the sim closes before the reader installs (another program holding the view).
        private readonly CoherentConnectionHealth _health = new();

        // The page this client connected to, claimed from the other clients of its kind (PageClaims) until its socket goes.
        private IDisposable? _pageClaim;

        // The last scrape error logged: each distinct one is logged once.
        private string? _lastScrapeError;

        // The page's own error text is never logged for this client (the A350 EFB tablet: a box can hold an account's identity).
        private readonly bool _withholdPageErrors;
        private const string WithheldPageError = "\u0000withheld";

        public bool IsBridgeConnected =>
            _connected && (DateTime.UtcNow - _lastGoodScrapeUtc).TotalSeconds < 5;

        /// <inheritdoc/>
        public bool SimKeepsRefusing => _health.SimKeepsRefusing;

        private CoherentPmdgEfbClient(string titleNeedle, string agentFile, string agentGlobal, string? side,
            string sideProbe = PmdgSideProbe, bool withholdPageErrors = false, int? pageId = null)
        {
            _withholdPageErrors = withholdPageErrors;
            _sideProbe = sideProbe;
            _titleNeedle = titleNeedle;
            _agentFile = agentFile;
            _agentGlobal = agentGlobal;
            _installMarker = agentGlobal.TrimStart('_') + "_INSTALLED";
            _side = side;
            _pageId = pageId;
            _syncContext = SynchronizationContext.Current;
        }

        /// <summary>
        /// The PMDG 737/777 tablet. <paramref name="side"/> picks Captain or First Officer — both
        /// are views titled "PMDGTablet", so the side probe is what tells them apart.
        /// </summary>
        public static CoherentPmdgEfbClient ForPmdg(string side)
            => new("PMDGTablet", "coherent-pmdg-efb-agent.js", "__MSFSBA_PMDG_EFB", side);

        /// <summary>
        /// The iniBuilds A350's OIS. Both views are titled "VCockpitNN - iniEfbA350" and their
        /// numbers follow load order, so the side is the page each loaded: the captain's
        /// ini-efb-a350-cpt.html, the first officer's ini-efb-a350-fo.html (live 2026-10-27).
        /// </summary>
        public static CoherentPmdgEfbClient ForA350Ois(bool firstOfficer)
            => new("iniEfbA350", "coherent-a350-ois-agent.js", "__MSFSBA_A350_OIS", firstOfficer ? "FO" : "CPT",
                A350OisSideProbe);

        /// <summary>
        /// The iniBuilds A350's EFB tablet (2.0.0). Its two views are titled "VCockpitNN - iniEfbA350V2_1" and "_2"; the side is the
        /// Index each page loaded (<see cref="A350EfbSideProbe"/>: "1" the captain's, "2" the first officer's), never the view's
        /// number. The OIS's views ("iniEfbA350") never match this needle; the OIS client's needle matches these views, and its probe
        /// answers nothing on them.
        /// </summary>
        public static CoherentPmdgEfbClient ForA350Efb(bool firstOfficer)
            => new("iniEfbA350V2", "coherent-a350-efb-agent.js", "__MSFSBA_A350_EFB", firstOfficer ? "2" : "1", A350EfbSideProbe,
                withholdPageErrors: true);

        /// <summary>
        /// The iniBuilds A350's FAP, the cabin's flight attendant panel. Two views ("VCockpitNN - iniFAPA350") show the same
        /// panel from the same L:vars, so no side probe: the first is taken and held (live 2026-10-30).
        /// </summary>
        public static CoherentPmdgEfbClient ForA350Fap()
            => new("iniFAPA350", "coherent-a350-fap-agent.js", "__MSFSBA_A350_FAP", side: null);

        /// <summary>
        /// The TFDi MD-11 EFB. One view ("VCockpit04 - TFDi_MD11_efb"), so no side probe.
        ///
        /// It ships as its own package (tfdidesign-aircraft-efb) rather than inside the aircraft,
        /// but it is still just a Coherent view — a React app mounted at #MSFS_REACT_MOUNT, with a
        /// real DOM. Verified live 2026-07-17: 112 elements, 8 buttons, zero canvases.
        /// </summary>
        public static CoherentPmdgEfbClient ForMd11()
            => new("TFDi_MD11_efb", "coherent-md11-efb-agent.js", "__MSFSBA_MD11_EFB", side: null);

        /// <summary>
        /// MSFS 2024's own tablet: ONE view, "Electronic Flight Bag"
        /// (coui://html_ui/efb_ui/efb_os/efb_ui.html), part of the sim's UI rather than any aircraft,
        /// so it is the same view on every MSFS 2024 aircraft. MSFS 2020 has none, and the client
        /// then never connects. Verified live 2026-10-19: the view keeps running with the toolbar
        /// tablet closed and the camera outside.
        /// </summary>
        public static CoherentPmdgEfbClient ForSimTablet()
            => new("Electronic Flight Bag", "coherent-sim-tablet-agent.js", "__MSFSBA_SIM_TABLET", side: null);

        /// <summary>
        /// One open MSFS 2024 toolbar panel (Weather, Camera, Communication, Custom Toolbar): a
        /// <c>Global/Panel.html</c> page of its own, held by its page id. Every panel page shares one
        /// URL and the sim translates their titles, so neither tells them apart; the caller found the
        /// id. The client connects to that id only while the page list holds it: a closed panel's page
        /// leaves the list, and the client then never connects to another page in its place.
        /// </summary>
        internal static CoherentPmdgEfbClient ForSimPanel(int pageId)
            => new($"sim panel page {pageId}", "coherent-sim-panel-agent.js", "__MSFSBA_SIM_PANEL", side: null, pageId: pageId);

        /// <summary>
        /// The Skyward Citation Sovereign+ (C680) vendor EFB: ONE view, "VCockpit09 - EFB" (panel.cfg
        /// VCockpit09, html_ui/.../C680/EFB/EFB.html), an in-sim instrument page on both simulators, so
        /// no side probe. Its reader keeps the C680's own page readers (columns, checklists, cover
        /// alerts) and hands the page over in this contract.
        /// </summary>
        public static CoherentPmdgEfbClient ForC680()
            => new(" - EFB", "coherent-c680-efb-agent.js", "__MSFSBA_C680_EFB", side: null);

        /// <summary>
        /// Asked first on every click from the form, with the element's agent idx: true means the
        /// owner handled the press itself and the click is not sent to the page. The sim tablet's
        /// synthetic "Load latest SimBrief plan" button is the one user: the app fetches the plan.
        /// </summary>
        public Func<int, bool>? ClickInterceptor { get; set; }

        /// <inheritdoc cref="IEfbGateSource.Gate"/>
        public Func<EfbGate?>? Gate { get; set; }

        /// <inheritdoc cref="IEfbGateSource.Where"/>
        public Func<string?>? Where { get; set; }

        // Closed right now? One call, one answer. A throwing gate counts as open (the window keeps working as before).
        private bool GateClosed()
        {
            try { return Gate?.Invoke() != null; }
            catch (Exception ex) { Log.Debug("SimConnect", $"CoherentPmdgEfbClient gate: {ex.Message}"); return false; }
        }
        private bool _gateWasClosed;

        /// <summary>
        /// Runs one expression in the view, on the client's socket (Coherent takes one per page), and
        /// returns its value: "" when the socket is not open, the call times out or the client is
        /// disposed (exit can dispose it while an import is between steps; reading the disposed
        /// token would throw).
        /// </summary>
        public Task<string> EvaluateAsync(string expression) => _disposed ? Task.FromResult("") : EvalAsync(expression);

        public void Start()
        {
            if (_cts != null)
            {
                // Stop() cancels _cts but intentionally does not null it (RunLoop may still be
                // unwinding on it), so Start() after Stop() used to be a SILENT no-op. Restart
                // is not a supported lifecycle — every call site dispose-and-recreates — so
                // fail loudly in Debug and log in Release rather than half-support it.
                if (_cts.IsCancellationRequested)
                {
                    Log.Debug("SimConnect", 
                        "CoherentPmdgEfbClient.Start() called after Stop() — not supported; create a new instance.");
                    System.Diagnostics.Debug.Assert(false,
                        "CoherentPmdgEfbClient: Start() after Stop() is a no-op. Dispose and create a new client instead.");
                }
                return;
            }
            _cts = new CancellationTokenSource();
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Resources", _agentFile);
                _agentJs = File.ReadAllText(path);
            }
            catch (Exception ex)
            {
                RaiseError($"Could not load EFB agent script {_agentFile}: {ex.Message}");
            }
            // With no agent script every EnsureConnected installs nothing -> never "installed" ->
            // RunLoop would spin forever, opening + aborting an inspector socket on the live tablet
            // every ReconnectDelayMs with only the single error above. Don't start the loop.
            if (string.IsNullOrEmpty(_agentJs))
            {
                RaiseError($"EFB agent script {_agentFile} is missing or empty; EFB unavailable.");
                return;
            }
            _ = Task.Run(() => RunLoop(_cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
            try { _ws?.Abort(); } catch { }
            _ws = null;
            ReleasePage();
            _connected = false;
            _agentInstalled = false;
        }

        /// <summary>
        /// Pause/resume the 600 ms tablet scrape poll — only poll while the tablet window is
        /// visible. The inspector socket and installed agent are KEPT WARM while idle so
        /// reactivation needs no reconnect or agent re-install.
        /// Re-activation forces a full re-push so the form fills in immediately.
        /// </summary>
        public void SetActive(bool active)
        {
            _active = active;
            if (active) { _lastElementsHash = ""; _forceNextPush = true; }
        }

        // ---- IMcduBridge command surface --------------------------------

        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null)
        {
            string? expr = BuildCommandExpression(command, payload);
            if (expr == null) return;
            // A press or a typed value waits its turn for the socket; a page withheld meanwhile (the tablet gone off or hidden) drops
            // it there, so it is never sent later to a page nobody sees.
            Func<bool>? sendOnlyIf = command is "click_display_element" or "set_element_value" ? PageCommandMayGo : null;
            _ = Task.Run(async () =>
            {
                try { TakeCommandAnswer(command, await EvalAsync(expr, _cts?.Token ?? CancellationToken.None, sendOnlyIf)); }
                catch { /* a dropped command self-heals on the next poll */ }
            });
        }

        /// <summary>The state push that tells the window its press or set was refused: the page changed and no longer holds the item
        /// (<c>command</c> says which of the two it was).</summary>
        internal const string StalePressType = "efb_press_stale";

        /// <summary>What the agent answered a command. "stale" (only the A350's three agents give it, and only to a press or a set that
        /// carries its item's key) means nothing was pressed or set: the window is told, and gets the page as it is now. Every other
        /// answer needs nothing, as before. Internal for the tests.</summary>
        internal void TakeCommandAnswer(string command, string answer)
        {
            if (answer != "stale") return;
            _lastElementsHash = "";
            _forceNextPush = true;
            Raise(StalePressType, new Dictionary<string, string> { ["command"] = command });
        }

        /// <summary>Whether a press or a typed value may go to the page now: not while the gate withholds it. Asked when the command
        /// is queued and again when it reaches the socket. Internal for the tests.</summary>
        internal bool PageCommandMayGo() => !GateClosed();

        /// <summary>The page's last scrape said the device is switched off (the A350 EFB tablet's cover, <c>{off:true}</c>); false
        /// for an agent that never says so. Read by the owner's <see cref="Gate"/>; any thread.</summary>
        public bool PageOff => _pageOff;
        private volatile bool _pageOff;

        /// <summary>Switches a device the page says is off on, as a sighted pilot does: the A350 EFB tablet agent's <c>powerOn()</c>, a
        /// press on its cover (the gate's button). Not held by the gate, whose own action it is; an agent with no such call does
        /// nothing. The next poll pushes the page as it is then.</summary>
        public void PressPowerCover()
        {
            _lastElementsHash = "";
            _forceNextPush = true;
            string expr = $"(window.{_agentGlobal} && {_agentGlobal}.powerOn) ? {_agentGlobal}.powerOn() : ''";
            _ = Task.Run(async () =>
            {
                try { await EvalAsync(expr); }
                catch { /* the next poll says whether it took */ }
            });
        }

        internal string? BuildCommandExpression(string command, Dictionary<string, string>? payload)
        {
            string Idx() => payload != null && payload.TryGetValue("index", out var i) ? i : "0";
            string Val() => payload != null && payload.TryGetValue("value", out var v) ? v : "";
            // The item's key, only from a window that checks its presses (the A350's OIS, tablet and FAP).
            string? key = payload != null && payload.TryGetValue("key", out var k) && k.Length > 0 ? k : null;

            switch (command)
            {
                case "get_display_elements":
                    // Force the next poll to re-push the current elements even if
                    // nothing changed, so a form opened mid-session fills in.
                    _lastElementsHash = "";
                    _forceNextPush = true;
                    return null;
                case "click_display_element":
                    // A closed gate withholds the page: nothing on it is pressed, whoever asks (the shell checks too).
                    if (GateClosed()) return null;
                    if (ClickInterceptor != null && int.TryParse(Idx(), out int clicked) && ClickInterceptor(clicked)) return null;
                    return $"window.{_agentGlobal} && {_agentGlobal}.clickElement({JsInt(Idx())}{(key != null ? "," + JsStr(key) : "")})";
                case "set_element_value":
                    if (GateClosed()) return null;   // nothing is typed into a withheld page
                    // Text typed into a secret box (FbwEfbForm.SetPayload: the A350's OIS and tablet only) tells the agent so, which then
                    // never quotes it; every other set is the expression it always was.
                    bool secret = payload != null && payload.TryGetValue("secret", out var s) && s == "true";
                    string more = key != null ? (secret ? ",true," : ",false,") + JsStr(key) : secret ? ",true" : "";
                    return $"window.{_agentGlobal} && {_agentGlobal}.setValue({JsInt(Idx())},{JsStr(Val())}{more})";
                default:
                    return null;
            }
        }

        private static string JsStr(string s) => JsonSerializer.Serialize(s);
        private static string JsInt(string s) => int.TryParse(s, out var n) ? n.ToString() : "0";

        // ---- connection + poll loop -------------------------------------

        private async Task RunLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!await EnsureConnected(ct))
                    {
                        await WaitBeforeRetry(ct);
                        continue;
                    }
                    // A gate that just opened: push the page as it is now, not the last one seen before it closed.
                    bool gateClosed = GateClosed();
                    if (_gateWasClosed && !gateClosed) { _lastElementsHash = ""; _forceNextPush = true; }
                    _gateWasClosed = gateClosed;
                    // Idle = connection + agent stay warm, but the heavy DOM scrape is paused.
                    if (_active) await PollOnce(ct);
                    await Task.Delay(_active ? PollIntervalMs : IdleIntervalMs, ct);
                }
                // Only BA's own shutdown ends the loop (COH-1): a send on a socket the sim closed throws
                // OperationCanceledException too, and stopping on it left the tablet unreachable until restart.
                catch (Exception ex) when (CoherentConnectionHealth.IsShutdown(ex, ct.IsCancellationRequested)) { break; }
                catch (Exception ex)
                {
                    Log.Debug("SimConnect", $"CoherentPmdgEfbClient loop: {ex.Message}");
                    _connected = false;
                    _agentInstalled = false;
                    try { _ws?.Abort(); } catch { }
                    _ws = null;
                    ReleasePage();
                    // Fail any in-flight Runtime.evaluate calls now instead of letting
                    // them hang until their per-call timeout (the socket is dead).
                    foreach (var kv in _pending) kv.Value.TrySetCanceled();
                    _pending.Clear();
                    try { await WaitBeforeRetry(ct); } catch { break; }
                }
            }
        }

        // The pause before the next connection attempt. While the sim keeps refusing (COH-1) it is
        // RefusedRetryDelayMs with the window open, and with the window hidden no attempt is made until
        // it opens again: a try at a view rebuild could take the view from the program holding it.
        private async Task WaitBeforeRetry(CancellationToken ct)
        {
            if (!_health.SimKeepsRefusing) { await Task.Delay(ReconnectDelayMs, ct); return; }
            bool wasHidden = !_active;
            var until = DateTime.UtcNow.AddMilliseconds(RefusedRetryDelayMs);
            while (true)
            {
                await Task.Delay(500, ct);
                if (!_active) { wasHidden = true; continue; }
                if (wasHidden || DateTime.UtcNow >= until) return;   // the window opened again, or the pause is over
            }
        }

        // debug.log gets one line each time SimKeepsRefusing changes, so it shows when the window was told.
        private void LogRefusalChange(bool wasRefusing)
        {
            bool refusing = _health.SimKeepsRefusing;
            if (refusing == wasRefusing) return;
            Log.Info("SimConnect", refusing
                ? $"CoherentPmdgEfbClient ({_titleNeedle}): the sim keeps closing the connection; another program may hold the view."
                : $"CoherentPmdgEfbClient ({_titleNeedle}): the sim no longer refuses the connection.");
        }

        private async Task<bool> EnsureConnected(CancellationToken ct)
        {
            if (_ws != null && _ws.State == WebSocketState.Open && _agentInstalled) return true;
            bool wasRefusing = _health.SimKeepsRefusing;

            // Socket still OPEN but the agent went missing (an eval timed out / the page
            // re-evaluated) — re-install the agent on the SAME socket instead of reconnecting.
            if (_ws != null && _ws.State == WebSocketState.Open)
            {
                string reinstall = await EvalAsync(_agentJs, ct);
                _agentInstalled = reinstall.IndexOf(_installMarker, StringComparison.Ordinal) >= 0;
                // A working connection clears any earlier close, or one later drop would read as a refusal.
                if (_agentInstalled) { _health.Installed(); LogRefusalChange(wasRefusing); _connected = true; return true; }
            }

            // CRITICAL: tear down any existing socket BEFORE opening a new one. Coherent GT
            // allows only ONE inspector connection per page — opening a SECOND socket while
            // the first is alive orphans the healthy one and blocks the page permanently.
            if (_ws != null)
            {
                try { _ws.Abort(); } catch { }
                try { _ws.Dispose(); } catch { }
                _ws = null;
                _agentInstalled = false;
            }
            ReleasePage();   // the page is chosen again below

            var (resolved, listRead) = await ResolveEfbPageId(ct);
            if (resolved is not { } page)
            {
                // Only a page list that was read and lacks the view clears a refusal; a slow or failed
                // request says nothing either way, and clearing on it would restart the episode.
                if (listRead) { _health.ViewNotListed(); LogRefusalChange(wasRefusing); }
                _connected = false;
                return false;
            }
            Interlocked.Exchange(ref _pageClaim, page.Claim)?.Dispose();
            // Stop() cancels, then releases: a claim stored after its release would hold the page from every later client.
            if (ct.IsCancellationRequested) { ReleasePage(); ct.ThrowIfCancellationRequested(); }

            var ws = new ClientWebSocket();
            var url = new Uri($"ws://127.0.0.1:19999/devtools/inspector/{page.Id}");
            try
            {
                // Per-attempt connect timeout (CoherentEvalClient pattern). Without it a
                // half-open debugger port can park ConnectAsync indefinitely — and in the
                // Display/EWD clients that wedges while HOLDING _connectLock.
                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectCts.CancelAfter(ConnectTimeoutMs);
                await ws.ConnectAsync(url, connectCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Timeout, NOT shutdown: returned as a plain failed attempt, so the loop waits and
                // tries again (RunLoop stops only on its own token, COH-1).
                try { ws.Dispose(); } catch { }
                ReleasePage();
                _connected = false;
                return false;
            }
            _ws = ws;
            foreach (var kv in _pending) kv.Value.TrySetCanceled();   // cancel evals orphaned by the reconnect (else they hang to timeout)
            _pending.Clear();
            _ = Task.Run(() => ReceiveLoop(ws, ct));

            // The sim closes a connection to a view another inspector already holds, within a second,
            // and the install's send then fails (as a WebSocketException, or as an
            // OperationCanceledException once the socket is aborted): both are a refusal, not shutdown.
            string install = "";
            bool sendFailed = false;
            try { install = await EvalAsync(_agentJs, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                sendFailed = true;
                Log.Debug("SimConnect", $"CoherentPmdgEfbClient install: {ex.Message}");
            }
            _agentInstalled = install.IndexOf(_installMarker, StringComparison.Ordinal) >= 0;
            _health.RecordInstall(_agentInstalled, sendFailed, socketOpen: ws.State == WebSocketState.Open);
            LogRefusalChange(wasRefusing);
            _connected = _agentInstalled;
            return _agentInstalled;
        }

        // Letting the page go forgets what it said: a device read as switched off (the A350 EFB tablet's cover) is not held off on that
        // old answer once the sim goes away or the client reconnects; the next scrape of the page says again.
        private void ReleasePage()
        {
            Interlocked.Exchange(ref _pageClaim, null)?.Dispose();
            _pageOff = false;
        }

        /// <summary>The page this client connects to, with its claim (none for a one-view EFB); no page when none answers.
        /// ListRead says whether the sim's page list was read at all, so a failed request is not taken for a view that is
        /// not listed.</summary>
        private async Task<((int Id, IDisposable? Claim)? Page, bool ListRead)> ResolveEfbPageId(CancellationToken ct)
        {
            try
            {
                string json = await _http.GetStringAsync($"{DebuggerBase}/pagelist.json", ct);
                // A page held by id (a sim panel): that id or nothing, never a title match.
                if (_pageId is int held)
                {
                    (int Id, IDisposable? Claim)? heldPage = CoherentEvalClient.ContainsPageId(json, held) ? (held, null) : null;
                    return (heldPage, true);
                }
                using var doc = JsonDocument.Parse(json);
                var candidates = new List<int>();
                foreach (var view in doc.RootElement.EnumerateArray())
                {
                    if (!view.TryGetProperty("title", out var t)) continue;
                    if ((t.GetString() ?? "").IndexOf(_titleNeedle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!view.TryGetProperty("id", out var idEl)) continue;
                    if (idEl.ValueKind == JsonValueKind.Number) candidates.Add(idEl.GetInt32());
                    else if (int.TryParse(idEl.GetString(), out var n)) candidates.Add(n);
                }
                // One-view EFB (MD-11): nothing to disambiguate, so skip the probe. It would open a
                // second inspector socket on the very page we are about to connect to — Coherent
                // allows only one per page — for an answer we already have.
                if (_side == null)
                {
                    (int Id, IDisposable? Claim)? only = candidates.Count > 0 ? (candidates[0], null) : null;
                    return (only, true);
                }

                if (await ClaimSidePageAsync(candidates, _side, id => EvalSideAsync(id, ct)) is { } picked)
                {
                    // Let the probe socket's close fully release the page before the main
                    // socket connects to the SAME id (Coherent allows ONE inspector per page).
                    try { await Task.Delay(200, ct); } catch (OperationCanceledException) { }
                    return ((picked.Page, picked.Claim), true);
                }
                return (null, true);
            }
            catch (Exception ex) { Log.Debug("SimConnect", $"ResolvePmdgTablet: {ex.Message}"); }
            return (null, false);
        }

        /// <summary>
        /// The first candidate whose side probe answers <paramref name="side"/>, claimed for the caller. Each candidate is
        /// claimed before its probe and released unless it is the one: a page another client holds or is probing (the
        /// other side's OIS or tablet, the same title) is skipped, as a socket opened on it would displace that client
        /// ([DBG-9], review 2026-10-29). Skipped, it is found on a later pass once its holder lets it go.
        /// </summary>
        internal static async Task<(int Page, IDisposable Claim)?> ClaimSidePageAsync(IReadOnlyList<int> candidates, string side,
            Func<int, Task<string>> probeSide)
        {
            foreach (int id in candidates)
            {
                var claim = PageClaims.TryClaim(id);
                if (claim == null) continue;
                bool kept = false;
                try
                {
                    if (string.Equals(await probeSide(id), side, StringComparison.OrdinalIgnoreCase)) { kept = true; return (id, claim); }
                }
                finally { if (!kept) claim.Dispose(); }
            }
            return null;
        }

        /// <summary>The pages these clients hold or are probing, process-wide: Coherent allows one inspector socket per page.</summary>
        internal static class PageClaims
        {
            private static readonly object Gate = new();
            private static readonly HashSet<int> Held = new();

            /// <summary>The page for the caller alone until the claim is disposed; null while another holds it.</summary>
            public static IDisposable? TryClaim(int pageId)
            {
                lock (Gate) { if (!Held.Add(pageId)) return null; }
                return new Claim(pageId);
            }

            /// <summary>Releases once, however often disposed, so a late second release never frees a claim taken since.</summary>
            private sealed class Claim : IDisposable
            {
                private readonly int _pageId;
                private int _released;
                public Claim(int pageId) => _pageId = pageId;
                public void Dispose()
                {
                    if (Interlocked.Exchange(ref _released, 1) != 0) return;
                    lock (Gate) Held.Remove(_pageId);
                }
            }
        }

        // One-shot WS eval of getTabletSide() on a candidate page (separate from the main socket).
        // Accumulates each CDP frame to EndOfMessage and reads the id==1 reply (robust to
        // fragmentation / interleaved frames); gracefully closes so Coherent releases the page.
        private async Task<string> EvalSideAsync(int pageId, CancellationToken ct)
        {
            var ws = new System.Net.WebSockets.ClientWebSocket();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(ConnectTimeoutMs);
                await ws.ConnectAsync(new Uri($"ws://127.0.0.1:19999/devtools/inspector/{pageId}"), cts.Token);
                var msg = JsonSerializer.Serialize(new { id = 1, method = "Runtime.evaluate", @params = new { expression = _sideProbe, returnByValue = true } });
                await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(msg), System.Net.WebSockets.WebSocketMessageType.Text, true, cts.Token);
                var buf = new byte[8192];
                using var ms = new System.IO.MemoryStream();
                for (int frame = 0; frame < 20; frame++)
                {
                    ms.SetLength(0);
                    System.Net.WebSockets.WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
                        if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) return "";
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);
                    try
                    {
                        using var d = JsonDocument.Parse(System.Text.Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                        var root = d.RootElement;
                        if (root.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var rid) && rid == 1)
                        {
                            if (root.TryGetProperty("result", out var outer) && outer.TryGetProperty("result", out var inner) && inner.TryGetProperty("value", out var val))
                                return val.GetString() ?? "";
                            return "";
                        }
                    }
                    catch { /* not our frame yet — keep reading */ }
                }
            }
            catch { }
            finally
            {
                try { await ws.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { }
                try { ws.Abort(); } catch { }
                try { ws.Dispose(); } catch { }
            }
            return "";
        }

        private async Task PollOnce(CancellationToken ct)
        {
            HandleScrape(await EvalAsync($"window.{_agentGlobal} ? {_agentGlobal}.scrape() : ''", ct));
        }

        /// <summary>One scrape's answer, as the poll reads it: the push, the dirty gate's "unchanged", the device's "off". Internal
        /// for the tests, which feed it the agent's answers.</summary>
        internal void HandleScrape(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                _agentInstalled = false; // agent gone (page reloaded) — reinstall next round
                return;
            }

            ScrapeResult? result;
            try { result = JsonSerializer.Deserialize<ScrapeResult>(raw); }
            catch { return; }
            if (result == null || !result.ok)
            {
                // A scrape that failed in the page (the agent's exception message, never page content) is logged once per
                // distinct error; the window keeps the last page (review 2026-10-29: it was dropped without a word).
                // A page whose boxes hold an account's identity (the A350 EFB tablet's 3rd Party tab, [A350-12]) can throw an
                // exception quoting one: its client logs a fixed line, once until a scrape succeeds, never the page's own text.
                if (result?.error is { Length: > 0 } error)
                {
                    string seen = _withholdPageErrors ? WithheldPageError : error;
                    if (seen != _lastScrapeError)
                    {
                        _lastScrapeError = seen;
                        Log.Warn("SimConnect", _withholdPageErrors
                            ? $"CoherentPmdgEfbClient ({_titleNeedle}) scrape failed (the page's error is not logged)"
                            : $"CoherentPmdgEfbClient ({_titleNeedle}) scrape failed: {error}");
                    }
                }
                return;
            }
            _lastScrapeError = null;

            _lastGoodScrapeUtc = DateTime.UtcNow;
            if (!_connectedPushSent)
            {
                _connectedPushSent = true;
                Raise("fbw_efb_connected", new Dictionary<string, string>());
            }

            // The device is switched off (the A350 EFB tablet's cover is shown): nothing of the page is read, the owner's gate says
            // so, and the page that comes back when it is switched on is pushed at once, even when it is the page last pushed.
            // An "unchanged" answer leaves the state as the last full scrape said it.
            if (!result.unchanged) _pageOff = result.off;
            if (result.off)
            {
                _lastElementsHash = "";
                return;
            }

            // Dirty-gate short-circuit: the agent's own MutationObserver saw no page change since
            // its last full scrape, so it skipped both full-tree traversals entirely and returned
            // no elements/page at all — keep whatever FbwEfbForm is already showing and skip the
            // parse/diff/hash work below untouched. The agent always does the FIRST scrape after
            // (re)injection in full (its own _everScraped latch), so this can only ever be true
            // once a real element set has already been pushed at least once this connection.
            //
            // EXCEPT when SetActive(true)/get_display_elements requested a forced re-fill
            // (_forceNextPush): that contract promises the form fills in immediately on
            // reactivation, so this can't just early-return and wait for the next dirty poll (up
            // to the ~6s FORCE_FULL_EVERY net). The cached elements are by definition still current
            // (the agent just told us nothing changed), so re-push them via the exact same
            // event/callback used for a real diff — no full scrape needed.
            if (result.unchanged)
            {
                if (_forceNextPush && _lastElementsData != null)
                {
                    Raise("fbw_efb_elements", _lastElementsData);
                    _forceNextPush = false;
                    return;
                }
                if (!_forceNextPush) return;
                // _forceNextPush is set but no element set has ever been cached on this connection
                // (e.g. a reactivation racing the very first scrape) — fall through instead of
                // early-returning so this poll's (possibly empty) result still gets processed and
                // _lastElementsHash mismatches, guaranteeing a push once real data does arrive.
            }

            var elements = result.elements ?? new List<ScrapeElement>();
            string elHash = ElementsSignature(result.page, elements);
            if (elHash != _lastElementsHash)
            {
                _lastElementsHash = elHash;
                var data = FlattenElements(result.page, elements);
                Raise("fbw_efb_elements", data);
                _lastElementsData = data;
                _forceNextPush = false;
            }
        }

        /// <summary>The push's flat key/value form of one scrape: <c>count</c>, <c>page</c> and <c>items.{i}.{field}</c>, which
        /// FbwEfbForm's parse reads back (a round-trip test holds the two key sets together).</summary>
        internal static Dictionary<string, string> FlattenElements(string? page, IReadOnlyList<ScrapeElement> elements)
        {
            {
                var data = new Dictionary<string, string>
                {
                    ["count"] = elements.Count.ToString(),
                    ["page"] = page ?? ""
                };
                for (int i = 0; i < elements.Count; i++)
                {
                    // The agent's STAMPED idx — this, not the list position i, is what
                    // clickElement/setValue look up. They diverge because the list is
                    // sorted+deduped after stamping.
                    data[$"items.{i}.aidx"] = elements[i].idx.ToString();
                    data[$"items.{i}.text"] = elements[i].text ?? "";
                    data[$"items.{i}.tag"] = elements[i].tag ?? "";
                    data[$"items.{i}.role"] = elements[i].role ?? "";
                    data[$"items.{i}.value"] = elements[i].value ?? "";
                    data[$"items.{i}.type"] = elements[i].controlType ?? "";
                    data[$"items.{i}.clickable"] = elements[i].clickable ? "true" : "false";
                    data[$"items.{i}.kind"] = elements[i].kind ?? "";
                    data[$"items.{i}.level"] = elements[i].level.ToString();
                    data[$"items.{i}.live"] = elements[i].live ?? "";
                    data[$"items.{i}.disabled"] = elements[i].disabled ? "true" : "false";
                    // Present only when the agent asked for it (the MD-11 stepper arrows and tiles);
                    // the form treats absence as false, so no other EFB's push changes by a byte.
                    if (elements[i].announceChange) data[$"items.{i}.announceChange"] = "true";
                    // The agent's stable reconcile key: the MD-11 tiles, stepper arrows and read-outs,
                    // whose label carries changing state. Present only when stamped, so a key-less
                    // agent's push is unchanged.
                    if (!string.IsNullOrEmpty(elements[i].key)) data[$"items.{i}.key"] = elements[i].key!;
                    // How a choice is applied: "enter" on Enter only, never at each arrow step (no reader sets it for a
                    // choice now; kept for any reader that asks), and an Enter-only text box (the in-sim toolbar's Weather
                    // time). Present only when the agent sets it, so no other EFB's push changes.
                    if (!string.IsNullOrEmpty(elements[i].commit)) data[$"items.{i}.commit"] = elements[i].commit!;
                    // That Enter-only box's own hint (the in-sim toolbar's Weather time). Present only when stamped, so
                    // no other reader's push changes by a byte.
                    if (!string.IsNullOrEmpty(elements[i].commitHint)) data[$"items.{i}.commitHint"] = elements[i].commitHint!;
                    // A text box whose value the device shows only masked (the C680 SimBrief ID and
                    // ACARS keys). Present only when stamped.
                    if (elements[i].masked) data[$"items.{i}.masked"] = "true";
                    // An item key a press moves focus to (the A350 OIS's); present only when the agent sets it, so no
                    // other EFB's push changes.
                    if (!string.IsNullOrEmpty(elements[i].jump)) data[$"items.{i}.jump"] = elements[i].jump!;
                    // A field never shown or read out (the A350 OIS's IDs under STREAMER MODE, a password); present only when set.
                    if (elements[i].secret) data[$"items.{i}.secret"] = "true";
                    // The three fields only the A350 tablet's reader sets, each present only when set, so no other reader's push
                    // changes by a byte: an account box read in plain (its value is shown, and kept out of everything said or
                    // logged, [A350-12]), a control's line without its hover text (said around the pilot's own press), and a word
                    // said after a list's value (a failure's "armed" or "active").
                    if (elements[i].sensitive) data[$"items.{i}.sensitive"] = "true";
                    if (!string.IsNullOrEmpty(elements[i].pressText)) data[$"items.{i}.pressText"] = elements[i].pressText!;
                    if (!string.IsNullOrEmpty(elements[i].valueNote)) data[$"items.{i}.valueNote"] = elements[i].valueNote!;
                    // An on/off switch whose press the shell does not echo (the A350 tablet's reader); present only when set.
                    if (elements[i].quietPress) data[$"items.{i}.quietPress"] = "true";
                    // Options for a real <select>; unit-separator joined.
                    if (elements[i].options is { Count: > 0 })
                        data[$"items.{i}.options"] = string.Join(OptionSeparator, elements[i].options!);
                    // Range (slider) bounds for controlType "range".
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    if (elements[i].min is { } mn) data[$"items.{i}.min"] = mn.ToString(inv);
                    if (elements[i].max is { } mx) data[$"items.{i}.max"] = mx.ToString(inv);
                    if (elements[i].step is { } sp) data[$"items.{i}.step"] = sp.ToString(inv);
                }
                return data;
            }
        }

        /// <summary>
        /// The push signature. FbwEfbForm is re-rendered only when this changes, so a field it
        /// renders or keys on that is missing here is a change the pilot never sees. It includes:
        /// <list type="bullet">
        /// <item>the stamped idx: a reorder must retarget click/set even when text and value are unchanged;</item>
        /// <item>the agent's reconcile key: the shell keys its node by it;</item>
        /// <item>a dropdown's option list: a list that changes under an unchanged value (a new
        /// airport's runways) would otherwise leave the old choices on screen.</item>
        /// </list>
        /// </summary>
        internal static string ElementsSignature(string? page, IReadOnlyList<ScrapeElement> elements)
        {
            var sb = new StringBuilder((page ?? "") + "|" + elements.Count + "|");
            foreach (var e in elements)
                sb.Append(e.idx).Append(':').Append(e.text).Append('/').Append(e.value)
                  .Append('/').Append(e.controlType).Append('/').Append(e.clickable ? '1' : '0')
                  .Append('/').Append(e.kind).Append('/').Append(e.level)
                  .Append('/').Append(e.disabled ? '1' : '0')
                  .Append('/').Append(e.key)
                  .Append('/').Append(e.commit)
                  .Append('/').Append(e.masked ? '1' : '0')
                  .Append('/').Append(e.secret ? '1' : '0')
                  .Append('/').Append(e.jump)
                  .Append('/').Append(e.options is { Count: > 0 } ? string.Join(OptionSeparator, e.options!) : "")
                  // The A350 tablet reader's three (FlattenElements): the shell renders on each of them.
                  .Append('/').Append(e.sensitive ? '1' : '0').Append('/').Append(e.pressText).Append('/').Append(e.valueNote)
                  // The same reader's fourth: the shell keeps or drops the press echo by it. Only where set, so every other
                  // reader's signature is what it was.
                  .Append(e.quietPress ? "/q" : "")
                  .Append('|');
            return sb.ToString();
        }

        // ---- Runtime.evaluate over the inspector socket -----------------

        private Task<string> EvalAsync(string expression) => EvalAsync(expression, _cts?.Token ?? CancellationToken.None);

        /// <summary>Takes the socket's turn (<paramref name="sendLock"/>), then sends, unless <paramref name="sendOnlyIf"/> says no
        /// once the turn is the caller's: a press queued behind a scrape for a page withheld meanwhile is dropped there, never sent.
        /// True when sent. Internal for the tests.</summary>
        internal static async Task<bool> SendUnlessWithheldAsync(SemaphoreSlim sendLock, Func<bool>? sendOnlyIf, Func<Task> send,
            CancellationToken ct)
        {
            await sendLock.WaitAsync(ct);
            try
            {
                if (sendOnlyIf != null && !sendOnlyIf()) return false;
                await send();
                return true;
            }
            finally { sendLock.Release(); }
        }

        // sendOnlyIf, when given, is asked once the socket is the caller's: false drops the
        // expression unsent ("" returned).
        internal async Task<string> EvalAsync(string expression, CancellationToken ct, Func<bool>? sendOnlyIf = null)
        {
            var ws = _ws;
            if (ws == null || ws.State != WebSocketState.Open) return "";

            int id = Interlocked.Increment(ref _msgId);
            var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;

            var msg = JsonSerializer.Serialize(new
            {
                id,
                method = "Runtime.evaluate",
                @params = new { expression, returnByValue = true }
            });

            byte[] bytes = Encoding.UTF8.GetBytes(msg);
            bool sent;
            try
            {
                sent = await SendUnlessWithheldAsync(_sendLock, sendOnlyIf,
                    () => ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct), ct);
            }
            catch { _pending.TryRemove(id, out _); throw; }
            if (!sent) { _pending.TryRemove(id, out _); return ""; }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(EvalTimeoutMs);
            using (timeout.Token.Register(() => tcs.TrySetCanceled()))
            {
                try
                {
                    JsonElement root = await tcs.Task;
                    return ExtractValue(root);
                }
                catch (OperationCanceledException) { return ""; }
                finally { _pending.TryRemove(id, out _); }
            }
        }

        private static string ExtractValue(JsonElement root)
        {
            if (root.TryGetProperty("result", out var outer)
                && outer.TryGetProperty("result", out var inner)
                && inner.TryGetProperty("value", out var val))
            {
                return val.ValueKind == JsonValueKind.String ? (val.GetString() ?? "") : val.ToString();
            }
            return "";
        }

        private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
        {
            var buf = new byte[131072];
            // Accumulate raw bytes and decode once at EndOfMessage — decoding each read
            // separately corrupts a multibyte UTF-8 char split across the read boundary.
            var ms = new System.IO.MemoryStream();
            try
            {
                while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                        if (res.MessageType == WebSocketMessageType.Close)
                        {
                            _connected = false; _agentInstalled = false;
                            return;
                        }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    DispatchMessage(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Debug("SimConnect", $"CoherentPmdgEfbClient receive: {ex.Message}");
            }
            finally
            {
                _connected = false; _agentInstalled = false;
                // No answer can come on a closed socket: fail its waiting evals now (the reader's
                // install among them), not at their 5 s timeout. Only while it is still the client's
                // socket, so an old socket's late end never fails the evals of the one after it.
                if (ReferenceEquals(_ws, ws))
                    foreach (var kv in _pending) kv.Value.TrySetCanceled();
            }
        }

        private void DispatchMessage(string text)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out int id))
                {
                    if (_pending.TryGetValue(id, out var tcs))
                        tcs.TrySetResult(root.Clone());
                }
            }
            catch { /* malformed frame — ignore */ }
        }

        private void Raise(string type, Dictionary<string, string> data)
        {
            var args = new EFBStateUpdateEventArgs { Type = type, Data = data };
            if (_syncContext != null) _syncContext.Post(_ => StateUpdated?.Invoke(this, args), null);
            else StateUpdated?.Invoke(this, args);
        }

        private void RaiseError(string message)
        {
            if (_syncContext != null) _syncContext.Post(_ => Error?.Invoke(message), null);
            else Error?.Invoke(message);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            _cts?.Dispose();
            _http.Dispose();
            // Intentionally NOT disposing _sendLock: the background RunLoop is not joined here and
            // may be pending on WaitAsync — disposing a SemaphoreSlim with waiters throws
            // ObjectDisposedException on the pool thread. Stop() cancels _cts, which unblocks the
            // waiter; the wait handle is never materialized, so nothing leaks.
        }

        // ---- scrape DTOs -------------------------------------------------

        private sealed class ScrapeResult
        {
            public bool ok { get; set; }
            // Dirty-gate short-circuit token from the agent's MutationObserver: true means the page
            // has not changed since the last full scrape, so `elements`/`page` are intentionally
            // absent — see the check in PollOnce.
            public bool unchanged { get; set; }
            // The device is switched off (the A350 EFB tablet's cover shown): no elements, the owner's gate withholds the page.
            public bool off { get; set; }
            public string? page { get; set; }
            public string? error { get; set; }
            public List<ScrapeElement>? elements { get; set; }
        }

        // internal, not private, so the xUnit suite can pin ElementsSignature.
        internal sealed class ScrapeElement
        {
            public int idx { get; set; }
            public string? kind { get; set; }
            public string? tag { get; set; }
            public string? role { get; set; }
            public string? text { get; set; }
            public string? value { get; set; }
            public string? controlType { get; set; }
            public bool clickable { get; set; }
            public int level { get; set; }
            public string? live { get; set; }
            public bool disabled { get; set; }
            // Agent opt-in: the shell may speak this control's post-press label change (the MD-11
            // stepper arrows and the tiles, whose label carries their own new state). Absent on
            // every other element — and on every other EFB's agent, so the identical lines in
            // CoherentEFBClient.cs (the flyPad client) are deliberately NOT given this field.
            public bool announceChange { get; set; }
            // Agent-stamped reconcile key for an element whose label carries changing state (the MD-11
            // reader only). The shell keys the node by it instead of the label; absent everywhere else.
            public string? key { get; set; }
            // How the shell applies a choice: "enter" on Enter only (no reader sets it for a choice now; kept for any reader
            // that asks), and makes the shell's text box post its set only on Enter (the in-sim toolbar's Weather time);
            // absent, as each change.
            public string? commit { get; set; }
            // Agent opt-in: that Enter-only box's own spoken hint (the in-sim toolbar's Weather time); absent
            // everywhere else, where the shell keeps the tablet's. Not in ElementsSignature.
            public string? commitHint { get; set; }
            // A text box the device shows masked (the C680 SimBrief ID and ACARS keys); absent elsewhere.
            public bool masked { get; set; }
            // The item key a press moves focus to (the A350 OIS); absent, focus stays.
            public string? jump { get; set; }
            // A field the shell never shows or reads out (the A350 OIS's IDs under STREAMER MODE, a password).
            public bool secret { get; set; }
            // An account box read in plain (the A350 tablet's 3rd Party boxes while its Streamer Mode is off, [A350-12]): the shell
            // shows its value, and its sets and their confirmations stay value-free. Never set together with secret.
            public bool sensitive { get; set; }
            // A control's line without its hover text (the A350 tablet's reader, for a control whose line carries a tooltip): what
            // the shell says around the pilot's own press, in place of the whole line. Absent, the line itself, as before.
            public string? pressText { get; set; }
            // A word the shell says after a list's value (the A350 tablet's failures: "armed", "active"); no part of the value.
            public string? valueNote { get; set; }
            // An on/off switch of the A350 tablet's (the owner, check 69: "Drop it on switches"): the shell says nothing at the
            // press itself, only the read-back of the new state (announceChange). Absent, the shell echoes the press as before.
            public bool quietPress { get; set; }
            public List<string>? options { get; set; }
            public double? min { get; set; }
            public double? max { get; set; }
            public double? step { get; set; }
        }
    }
}
