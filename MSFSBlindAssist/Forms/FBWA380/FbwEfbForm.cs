using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.FBWA380;

/// <summary>
/// Accessible reader for the FlyByWire flyPad EFB (flyPadOS 3) — SHARED by the
/// A32NX and A380X flyPads, and reused a third time for the A380 OANS airport map
/// (driven by CoherentNDClient instead of CoherentEFBClient). The window title and
/// device noun ("flyPad" / "OANS") are constructor parameters; everything else is
/// generic over IMcduBridge, so it is not A380-specific despite the folder.
///
/// DESIGN — WebView2 "browser mode" with a native-control fallback
/// ---------------------------------------------------------------
/// The flyPad is a live React web app reached through the Coherent GT
/// debugger (CoherentEFBClient, no injection). Its page is scraped into a
/// flat element list. We render that list two ways:
///
///   • BROWSER MODE (default): the elements are rendered as a real semantic
///     HTML document inside an embedded WebView2 (Edge/Chromium). Because
///     WebView2 exposes a genuine UI-Automation accessibility tree, the
///     screen reader gets true browse mode for free — heading quick-nav (H),
///     link quick-nav (K), arrow-by-line reading, real edit fields, and
///     aria-live regions — exactly like browsing a web page. User actions
///     (click / type) are posted back to C# via window.chrome.webview and
///     proxied to the live flyPad through the same Coherent agent.
///
///   • LIST MODE (silent fallback): the original flat list of native WinForms
///     controls (Tab / Shift+Tab). Used automatically ONLY if WebView2 fails
///     to initialise; there is no user-facing toggle.
///
/// Both modes share the exact same data flow: elements arrive via
/// IMcduBridge.StateUpdated; commands go out via IMcduBridge.EnqueueCommand
/// (get_display_elements / click_display_element / set_element_value).
/// </summary>
public class FbwEfbForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const string StateTypeElements = "fbw_efb_elements";
    private const string StateTypeConnected = "fbw_efb_connected";
    private const char OptionSeparator = (char)0x1f;
    // The browser shell's own marker for a control the EFB has greyed out (buildEl / patchEl),
    // which the native list fallback uses too. NOT the same rendering on both sides, though: the
    // shell appends it to BUTTONS and LINKS only (:974, :982, :1039) and leaves a checkbox, select
    // or field to the native disabled attribute a reader already announces, while list mode
    // appends it to every control — a WinForms control deliberately kept in the tab order
    // (Enabled stays true) carries no such attribute for a reader to find.
    private const string DimmedSuffix = ", dimmed";

    private readonly IMcduBridge _bridgeServer;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly string _windowTitle;
    private readonly string _deviceNoun; // "flyPad" or "OANS" — used in status text
    private readonly string _deviceLabel; // human name of the tablet shown in the in-page heading /
                                          // accessible names ("flyPad" for FBW, "Universal Flight
                                          // Tablet" for PMDG). Keeps FlyByWire wording off other aircraft.
    private readonly string _notConnectedHint; // what to check while not connected (F6, status line)
    private bool _refusalAnnounced;            // this refusal has been spoken (or left to the page's line)
    private bool _wasVisible;                  // the window's visibility at the last status tick
    private string? _waitingLineSent;          // the page's waiting line as last pushed (null: page's own)

    private Label _statusLabel = null!;
    private Label _pageLabel = null!;
    private Panel _contentPanel = null!;
    private WebView2 _webView = null!;

    private IntPtr _previousWindow = IntPtr.Zero;
    private bool _bridgeConnected;
    private bool _initialPushReceived;
    private List<EFBElement> _elements = new();
    private string _currentPage = "";
    private string _previousAnnouncedPage = "";
    // The alerts/confirmation cards spoken and still on screen (key, or text when keyless), so a
    // popped-up alert announces once (not every poll) and again only after it has gone and returned.
    private readonly HashSet<string> _announcedAlerts = new();
    // The list ApplyElements last read, and the alerts of every pushed list a newer push replaced
    // before ApplyElements read it: a reader may put an alert in one push only (the sim panel
    // reader does), and two pushes can arrive within one turn of the UI thread. Locked on itself.
    private volatile List<EFBElement>? _readElements;
    private readonly List<(string Kind, string? Key, string Text)> _unreadAlerts = new();

    // Browser mode = WebView2 semantic document; otherwise the native list.
    private bool _useBrowser = true;
    private bool _webViewReady;
    private bool _webViewFailed;
    private string? _pendingRenderJson;
    // Render coalescing: the ~400ms scrape poll can push renders faster than the
    // WebView2 applies them. We run ONE ExecuteScriptAsync at a time and keep only
    // the LATEST queued render — so navigation never piles up dozens of overlapping
    // script executions (the "crashes when moving through the EFB" / refresh-rate issue).
    private bool _renderInFlight;
    private string? _queuedRender;

    // Maps a flyPad element index to the native control rendering it (list mode).
    private readonly Dictionary<int, RenderedControl> _rendered = new();
    private string _lastStructureSignature = "";
    private bool _suppressControlEvents;

    private System.Windows.Forms.Timer _statusTimer = null!;

    public FbwEfbForm(IMcduBridge bridgeServer, ScreenReaderAnnouncer announcer,
                          string? windowTitle = null, string? deviceNoun = null, string? pageLabel = null,
                          string? notConnectedHint = null)
    {
        _bridgeServer = bridgeServer;
        _announcer = announcer;
        _windowTitle = windowTitle ?? "FBW flyPad EFB";
        _deviceNoun = deviceNoun ?? "flyPad";
        // In-page heading / accessible-name noun. Defaults to "flyPad" so the FBW flyPad and the
        // A380 OANS reuse are byte-identical; PMDG passes "Universal Flight Tablet".
        _deviceLabel = pageLabel ?? "flyPad";
        // The in-sim tablet passes its own (it depends on no aircraft); every other tablet the general one.
        _notConnectedHint = notConnectedHint ?? DefaultNotConnectedHint;

        InitializeComponent();
        WireEvents();

        _statusTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _statusTimer.Tick += (_, _) => UpdateStatusLabel();
        _statusTimer.Start();

        _bridgeServer.StateUpdated += OnBridgeStateUpdated;
        _ = InitWebViewAsync();
    }

    public void ShowForm()
    {
        _previousWindow = GetForegroundWindow();
        if (!Visible) Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        _bridgeServer.EnqueueCommand("get_display_elements");
        FocusContent();
    }

    private void InitializeComponent()
    {
        SuspendLayout();

        Text = _windowTitle;
        ClientSize = new Size(720, 620);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        _statusLabel = new Label
        {
            Text = "EFB bridge: connecting…",
            Location = new Point(10, 10),
            Size = new Size(700, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = "EFB bridge status"
        };
        Controls.Add(_statusLabel);

        _pageLabel = new Label
        {
            Text = "Page: (unknown)",
            Location = new Point(10, 36),
            Size = new Size(700, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = $"Current {_deviceLabel} page"
        };
        Controls.Add(_pageLabel);

        var contentBounds = new Rectangle(10, 62, 700, 506);

        // Browser view (primary).
        _webView = new WebView2
        {
            Location = contentBounds.Location,
            Size = contentBounds.Size,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = $"{_deviceLabel} page (browser view)",
            Visible = true
        };
        Controls.Add(_webView);

        // List view (fallback) — same bounds, hidden until needed.
        _contentPanel = new Panel
        {
            Location = contentBounds.Location,
            Size = contentBounds.Size,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AutoScroll = true,
            BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = $"{_deviceLabel} page content (list view)",
            AccessibleDescription = $"Interactive controls for the current {_deviceLabel} page. Tab between them; F5 refreshes.",
            Visible = false
        };
        Controls.Add(_contentPanel);

        // (No "Refresh" button — F5 refreshes; a dedicated button was redundant clutter.)

        ResumeLayout(true);
    }

    private void WireEvents()
    {
        FormClosing += (s, e) =>
        {
            // Let real app/OS shutdown through: Application.Exit raises FormClosing on
            // every open form (hidden included) and ABORTS the whole exit if any form
            // cancels — an unconditional cancel here left the auto-updater stalled
            // against a still-running exe. Everything else still hides.
            if (e.CloseReason is CloseReason.ApplicationExitCall
                or CloseReason.WindowsShutDown
                or CloseReason.TaskManagerClosing)
            {
                return;
            }

            e.Cancel = true;
            Hide();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };

        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.F5)
            {
                _bridgeServer.EnqueueCommand("get_display_elements");
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F6)
            {
                AnnounceSelfTest();
                e.Handled = true;
            }
        };
    }

    // On-demand spoken connection/self-test (F6). The status label is always live,
    // but a blind user shouldn't have to hunt for it — F6 speaks the same state.
    // Shared by both flyPads and the OANS view (uses _deviceNoun).
    private void AnnounceSelfTest()
    {
        bool reallyConnected = _bridgeConnected && _bridgeServer.IsBridgeConnected;
        string msg;
        if (reallyConnected && _initialPushReceived)
            msg = $"{_deviceNoun} connected. Page {(string.IsNullOrEmpty(_currentPage) ? "unknown" : _currentPage)}. {_elements.Count} elements.";
        else if (reallyConnected)
            msg = $"{_deviceNoun} connected, waiting for content.";
        else
            msg = NotConnectedText(_deviceNoun, _notConnectedHint, Refused);
        _announcer.Announce(msg);
    }

    // The bridge reports that the sim keeps closing its connection (another program holds the view).
    private bool Refused => _bridgeServer is IConnectionRefusalSource s && s.SimKeepsRefusing;

    /// <summary>What to check while a tablet window is not connected, for every tablet but the in-sim one.</summary>
    internal const string DefaultNotConnectedHint = "Make sure the aircraft is loaded and the tablet is powered on.";

    /// <summary>The in-sim tablet's hint (MainForm passes it): that tablet depends on no aircraft.</summary>
    internal const string SimTabletNotConnectedHint = "Make sure MSFS 2024 is running and a flight is loaded.";

    /// <summary>Why the window cannot connect when the sim keeps closing the connection.</summary>
    internal const string RefusedReason = "The simulator keeps closing the connection; another program may be using it.";

    /// <summary>F6's and the status line's not-connected sentence. Internal for the tests.</summary>
    internal static string NotConnectedText(string noun, string hint, bool refused) =>
        $"{noun} not connected. {(refused ? RefusedReason : hint)}";

    /// <summary>The page's line before any content has loaded: its own "Waiting for the …" text, or that
    /// with the refusal reason. Null once content has loaded, as the page then shows the tablet.
    /// Internal for the tests.</summary>
    internal static string? WaitingLine(string label, bool contentLoaded, bool refused) =>
        contentLoaded ? null
        : refused ? $"Waiting for the {label}. {RefusedReason}"
        : $"Waiting for the {label}…";

    /// <summary>What the window does about a refusal at a status tick.</summary>
    internal enum RefusalCue
    {
        /// <summary>Nothing: no refusal, already said, or the window is hidden.</summary>
        None,
        /// <summary>Speak the not-connected sentence once.</summary>
        Speak,
        /// <summary>Say nothing and count it as said: the window just opened onto the page's waiting
        /// line, which carries the reason and which the screen reader reads (CORE-7).</summary>
        PageSaysIt,
    }

    /// <summary>The refusal is said once each time the window is open (CORE-7: a change the pilot did not
    /// trigger): spoken when it starts while open, and when the window opens onto it after the tablet's
    /// content had loaded (the page then shows the old tablet as if live); left to the page only when the
    /// window opens onto it before content loaded AND the page already showed the reason
    /// (<paramref name="pageShowsReason"/>: browser mode, the refused line pushed before the window
    /// opened). Without that line on the page (list mode, a failed push, a refusal first seen just after
    /// opening) it is spoken. Internal for the tests.</summary>
    internal static RefusalCue RefusalCueFor(bool refused, bool announced, bool visible, bool wasVisible, bool contentLoaded,
                                             bool pageShowsReason)
    {
        if (!refused || announced || !visible) return RefusalCue.None;
        return !wasVisible && !contentLoaded && pageShowsReason ? RefusalCue.PageSaysIt : RefusalCue.Speak;
    }

    // ---- WebView2 setup ---------------------------------------------------

    private async Task InitWebViewAsync()
    {
        try
        {
            await _webView.EnsureCoreWebView2Async();
            var s = _webView.CoreWebView2.Settings;
            s.AreDefaultContextMenusEnabled = false;
            s.AreDevToolsEnabled = false;
            s.IsZoomControlEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            // If the WebView2 render/browser process dies, don't let it take the host
            // with it: mark not-ready (so pushes queue instead of throwing) and try one
            // reload. The native list view remains as a backstop if it can't recover.
            _webView.CoreWebView2.ProcessFailed += OnWebViewProcessFailed;
            _webView.CoreWebView2.NavigationCompleted += OnWebViewNavigationCompleted;
            _webView.CoreWebView2.NavigateToString(BuildPageHtml());
        }
        catch (Exception ex)
        {
            Log.Debug("Forms", $"WebView2 init failed: {ex.Message}");
            _webViewFailed = true;
            _useBrowser = false;
            SafeBeginInvoke(() => { SwitchToListMode(); ApplyElements(); });
        }
    }

    private void SwitchToListMode()
    {
        _useBrowser = false;
        _webView.Visible = false;
        _contentPanel.Visible = true;
    }

    // Marshal to the UI thread, tolerating the form being torn down between the IsHandleCreated
    // check and the BeginInvoke. OnBridgeStateUpdated fires on the CoherentEFBClient receive-pool
    // thread, so an aircraft swap can destroy the handle mid-flight — an unguarded BeginInvoke would
    // then throw on the pool thread (unobserved), which the sibling OANS/RMP forms already guard.
    private void SafeBeginInvoke(Action action)
    {
        // ObjectDisposedException derives from InvalidOperationException, so one catch covers both.
        try { if (IsHandleCreated) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    // ---- incoming elements ------------------------------------------------

    private void OnBridgeStateUpdated(object? sender, EFBStateUpdateEventArgs e)
    {
        if (e.Type == StateTypeConnected)
        {
            _bridgeConnected = true;
            SafeBeginInvoke(UpdateStatusLabel);
            return;
        }
        if (e.Type != StateTypeElements) return;

        _bridgeConnected = true;
        _initialPushReceived = true;

        e.Data.TryGetValue("page", out string? page);
        if (page != null) _currentPage = page;

        var byIndex = new SortedDictionary<int, EFBElement>();
        foreach (var kv in e.Data)
        {
            if (!kv.Key.StartsWith("items.")) continue;
            var parts = kv.Key.Split('.');
            if (parts.Length != 3) continue;
            if (!int.TryParse(parts[1], out int idx)) continue;
            if (!byIndex.TryGetValue(idx, out var el))
            {
                el = new EFBElement { Index = idx };
                byIndex[idx] = el;
            }
            switch (parts[2])
            {
                case "aidx":      el.AgentIdx = int.TryParse(kv.Value, out var ai) ? ai : 0; break;
                case "text":      el.Text = kv.Value; break;
                case "tag":       el.Tag = kv.Value; break;
                case "role":      el.Role = kv.Value; break;
                case "value":     el.Value = kv.Value; break;
                case "type":      el.ControlType = kv.Value; break;
                case "clickable": el.Clickable = kv.Value == "true"; break;
                case "kind":      el.Kind = kv.Value; break;
                case "level":     el.Level = int.TryParse(kv.Value, out var lv) ? lv : 0; break;
                case "live":      el.Live = kv.Value; break;
                case "disabled":  el.Disabled = kv.Value == "true"; break;
                case "announceChange": el.AnnounceChange = kv.Value == "true"; break;
                case "key":       el.Key = kv.Value; break;
                case "commit":    el.Commit = kv.Value; break;
                case "commitHint": el.CommitHint = kv.Value; break;
                case "masked":    el.Masked = kv.Value == "true"; break;
                case "options":   el.Options = string.IsNullOrEmpty(kv.Value) ? null : kv.Value.Split(OptionSeparator); break;
                case "min":       el.Min = ParseInv(kv.Value); break;
                case "max":       el.Max = ParseInv(kv.Value); break;
                case "step":      el.Step = ParseInv(kv.Value); break;
            }
        }
        // The list this push replaces, if ApplyElements never read it: its alerts are still to be spoken.
        var replaced = _elements;
        if (!ReferenceEquals(replaced, _readElements))
            lock (_unreadAlerts)
                foreach (var old in replaced)
                    if (old.Kind == "alert") _unreadAlerts.Add((old.Kind, old.Key, old.Text));
        _elements = byIndex.Values.ToList();
        SafeBeginInvoke(ApplyElements);
    }

    private void UpdateStatusLabel()
    {
        bool reallyConnected = _bridgeConnected && _bridgeServer.IsBridgeConnected;
        bool refused = !reallyConnected && Refused;   // read once: the label and the cue agree
        string desired;
        if (reallyConnected && _initialPushReceived)
            desired = $"{_deviceNoun} connected ({_elements.Count} elements)";
        else if (reallyConnected)
            desired = $"{_deviceNoun} connected — waiting for content…";
        else
            desired = NotConnectedText(_deviceNoun, _notConnectedHint, refused);
        if (_statusLabel.Text != desired) _statusLabel.Text = desired;

        // Hidden or no longer refused: the next time the window is open onto a refusal, it is said again.
        if (!refused || !Visible) _refusalAnnounced = false;
        // What the page showed before this tick's push: the refused line, put there while the window was hidden.
        bool pageShowsReason = _useBrowser && !_webViewFailed && _webViewReady
            && _waitingLineSent == WaitingLine(_deviceLabel, contentLoaded: false, refused: true);
        var cue = RefusalCueFor(refused, _refusalAnnounced, Visible, _wasVisible, _initialPushReceived, pageShowsReason);
        if (cue == RefusalCue.Speak)
            _announcer.Announce(NotConnectedText(_deviceNoun, _notConnectedHint, refused: true));
        if (cue != RefusalCue.None) _refusalAnnounced = true;
        _wasVisible = Visible;

        string? line = WaitingLine(_deviceLabel, _initialPushReceived, refused);
        if (line != null && line != _waitingLineSent) PushWaitingLine(line);
    }

    // Puts the page's waiting line in place (window.__setWaiting, which acts only before the first
    // render). Retried on the next status tick while the WebView is not ready, or after a failed push.
    private async void PushWaitingLine(string line)
    {
        if (!_useBrowser || _webViewFailed || !_webViewReady || IsDisposed || Disposing
            || _webView == null || _webView.IsDisposed || _webView.CoreWebView2 == null)
            return;
        _waitingLineSent = line;
        try
        {
            await _webView.CoreWebView2.ExecuteScriptAsync("window.__setWaiting(" + JsonSerializer.Serialize(line) + ")");
        }
        catch (Exception ex)
        {
            Log.Debug("Forms", $"waiting line push failed: {ex.Message}");
            // Not on the page: forget it, so the next tick sends it again and the cue does not count on it.
            if (_waitingLineSent == line) _waitingLineSent = null;
        }
    }

    private void ApplyElements()
    {
        _pageLabel.Text = $"Page: {(string.IsNullOrEmpty(_currentPage) ? "(unknown)" : _currentPage)}";

        // Auto-announce a popped-up alert/confirmation card (e.g. "Success: Tablet preferences were
        // updated.") the moment it appears. The agent flags it kind 'alert'; the browser/list render
        // still SHOWS it (+ its OK button stays clickable), but a screen reader won't reliably speak
        // a dynamically-injected alert, so we announce it app-side — immediate (it interrupts), once
        // per appearance. Forgotten when the alert is gone so re-showing it speaks again. The flyPad
        // can list several at once (its error notices), each under its own key, so a repeat of the
        // same error text under a new key speaks again. An alert is its key AND its text: the
        // BlueBird 757 tablet keeps one alert under the fixed key "alert" whose words change, and
        // each new text is a new alert.
        // First the alerts of pushes this call never saw (replaced before it ran), then this list's.
        var elements = _elements;
        _readElements = elements;
        List<(string Kind, string? Key, string Text)> unread;
        lock (_unreadAlerts) { unread = _unreadAlerts.ToList(); _unreadAlerts.Clear(); }
        var fresh = TakeNewAlerts(unread.Concat(elements.Select(e => (e.Kind, (string?)e.Key, e.Text))), _announcedAlerts);
        if (fresh.Count > 0) _announcer.AnnounceImmediate(JoinAlerts(fresh));

        if (_useBrowser && !_webViewFailed)
        {
            // The browser document carries the page name in an aria-live region,
            // so the screen reader announces page changes itself — no app TTS.
            PushToBrowser(BuildRenderJson());
        }
        else
        {
            if (!string.IsNullOrEmpty(_currentPage) && _currentPage != _previousAnnouncedPage)
            {
                _announcer.Announce($"{_deviceLabel} page: " + _currentPage);
                _previousAnnouncedPage = _currentPage;
            }
            string signature = StructureSignature();
            if (signature == _lastStructureSignature && _rendered.Count > 0)
                UpdateControlsInPlace();
            else
                RebuildControls(signature);
        }

        UpdateStatusLabel();
    }

    /// <summary>What makes an alert the same alert from one push to the next: its key and its text
    /// (the text alone when it has no key). Internal for the tests.</summary>
    internal static string AlertIdentity(string? key, string text) =>
        string.IsNullOrEmpty(key) ? text : key + "\u001f" + text;

    /// <summary>The alerts in one push not spoken yet, in order. <paramref name="announced"/> becomes
    /// the alerts this push shows, so an alert that goes and comes back speaks again. Internal for
    /// the tests.</summary>
    internal static List<string> TakeNewAlerts(IEnumerable<(string Kind, string? Key, string Text)> items, HashSet<string> announced)
    {
        var present = new HashSet<string>();
        var fresh = new List<string>();
        foreach (var (kind, key, text) in items)
        {
            if (kind != "alert" || string.IsNullOrWhiteSpace(text)) continue;
            string id = AlertIdentity(key, text);
            if (present.Add(id) && !announced.Contains(id)) fresh.Add(text);
        }
        announced.Clear();
        announced.UnionWith(present);
        return fresh;
    }

    /// <summary>Several alerts that arrived together, as one announcement: ". " between them, or
    /// only a space after one that already ends a sentence. Internal for the tests.</summary>
    internal static string JoinAlerts(IReadOnlyList<string> texts)
    {
        var sb = new StringBuilder();
        foreach (string t in texts)
        {
            if (sb.Length > 0)
            {
                char last = sb[sb.Length - 1];
                sb.Append(last is '.' or '!' or '?' ? " " : ". ");
            }
            sb.Append(t.Trim());
        }
        return sb.ToString();
    }

    // ---- browser-mode rendering ------------------------------------------

    private string BuildRenderJson()
    {
        var items = _elements.Select(e => new
        {
            idx = e.AgentIdx,
            kind = e.Kind,
            tag = e.Tag,
            role = e.Role,
            text = e.Text,
            value = e.Value,
            controlType = e.ControlType ?? "",
            clickable = e.Clickable,
            level = e.Level,
            live = e.Live,
            disabled = e.Disabled,
            announceChange = e.AnnounceChange,
            key = e.Key,
            commit = e.Commit,
            commitHint = e.CommitHint,
            masked = e.Masked,
            options = e.Options,
            min = e.Min,
            max = e.Max,
            step = e.Step
        });
        return JsonSerializer.Serialize(new { page = _currentPage, items });
    }

    private async void PushToBrowser(string json)
    {
        // Disposed/closing guard — the poll runs on a background thread and marshals
        // here; the form/WebView can be torn down between the check and the call.
        if (IsDisposed || Disposing || _webView == null || _webView.IsDisposed
            || !_webViewReady || _webView.CoreWebView2 == null)
        {
            _pendingRenderJson = json;
            return;
        }
        // Coalesce: if a render is already running, keep only the newest and bail.
        if (_renderInFlight) { _queuedRender = json; return; }
        _renderInFlight = true;
        try
        {
            // AWAIT it (not fire-and-forget) so a fault — e.g. the WebView2 went away
            // mid-navigation — is caught HERE instead of becoming an unobserved task
            // exception that could crash the process.
            await _webView.CoreWebView2.ExecuteScriptAsync("window.__render(" + json + ")");
        }
        catch (Exception ex)
        {
            Log.Debug("Forms", $"render push failed: {ex.Message}");
        }
        finally
        {
            _renderInFlight = false;
            // Apply the most recent render that arrived while this one was running.
            if (_queuedRender != null && !IsDisposed && !Disposing)
            {
                string next = _queuedRender;
                _queuedRender = null;
                PushToBrowser(next);
            }
            else
            {
                _queuedRender = null;
            }
        }
    }

    // Named handlers (not inline lambdas) so Dispose can detach them — a late ProcessFailed
    // → Reload → NavigationCompleted must not fire against a disposed WebView2.
    private void OnWebViewProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        Log.Debug("Forms", $"WebView2 process failed: {args.ProcessFailedKind}");
        _webViewReady = false;
        _renderInFlight = false;
        try { if (!IsDisposed && _webView?.CoreWebView2 != null) _webView.CoreWebView2.Reload(); } catch { }
    }

    private void OnWebViewNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (IsDisposed) return;
        _webViewReady = true;
        _waitingLineSent = null;   // a (re)loaded page has its own line again: the next status tick re-sends ours
        if (_pendingRenderJson != null) { PushToBrowser(_pendingRenderJson); _pendingRenderJson = null; }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string body;
        try { body = e.TryGetWebMessageAsString(); }
        catch { return; }
        if (string.IsNullOrEmpty(body)) return;

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            string type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            string idx = root.TryGetProperty("idx", out var i) ? i.ToString() : "0";

            if (type == "click")
            {
                _bridgeServer.EnqueueCommand("click_display_element",
                    new Dictionary<string, string> { ["index"] = idx });
                // flyPad nav changes the route; force a fresh scrape shortly after.
                var tm = new System.Windows.Forms.Timer { Interval = 450 };
                tm.Tick += (_, _) => { tm.Stop(); tm.Dispose(); _bridgeServer.EnqueueCommand("get_display_elements"); };
                tm.Start();
            }
            else if (type == "set")
            {
                string value = root.TryGetProperty("value", out var v) ? v.GetString() ?? "" : "";
                string ctype = root.TryGetProperty("controlType", out var c) ? c.GetString() ?? "" : "";
                _bridgeServer.EnqueueCommand("set_element_value", new Dictionary<string, string>
                {
                    ["index"] = idx,
                    ["value"] = value,
                    ["controlType"] = ctype
                });
            }
            else if (type == "refresh")
            {
                // F5 inside the WebView2 (it captures the key before the form does).
                _bridgeServer.EnqueueCommand("get_display_elements");
            }
        }
        catch { /* malformed message — ignore */ }
    }

    // ---- list-mode rendering (fallback) ----------------------------------

    // STRUCTURE = which kind of control each element renders as, and its label — the things that
    // decide what CreateControlFor builds and how tall it is. Disabled is deliberately NOT here: it
    // is per-control STATE, applied to the control already on screen by ApplyDisabledInPlace.
    // Including it made every greyed-out flip whose label did not change (a SimBrief fetch disabling
    // Import, "Save Preferences" becoming enabled) take the RebuildControls arm on the ~600 ms poll,
    // which does Controls.Clear() and recreates everything — throwing the screen reader's focus off
    // the control the pilot was on, mid-interaction. That is the same failure the browser shell's
    // keyed in-place reconcile exists to prevent, one layer down; the shell already patches disabled
    // in place (patchEl), and this is the fallback catching up with it. The key IS here: a flyPad
    // notice repeated under a new key (notice:1, then notice:2) shows the same text in the same rows,
    // and only a rebuild gives its row the identity RestoreListFocus looks for.
    private string StructureSignature()
    {
        return _currentPage + "" + string.Join("",
            _elements.Select(e => e.Index + "|" + (e.ControlType ?? "") + "|" + e.Clickable + "|" + e.Tag + "|" + e.Text + "|" + e.Key));
    }

    // The base (un-dimmed) label each control type shows, derived in ONE place so the build path and
    // the in-place disabled patch can never drift on what the label without ", dimmed" is.
    private static string CheckBoxLabel(EFBElement el) => string.IsNullOrEmpty(el.Text) ? "(unnamed checkbox)" : el.Text;
    private static string FieldLabel(EFBElement el) => string.IsNullOrEmpty(el.Text) ? "(unnamed field)" : el.Text;
    private static string FieldCaption(EFBElement el) => FieldLabel(el) + (el.ControlType is "select" or "radiogroup" ? " (choice — type a value)" : "");
    private static string ButtonLabel(EFBElement el) => string.IsNullOrEmpty(el.Text) ? "(unnamed button)" : el.Text;

    private int InnerWidth()
    {
        int w = _contentPanel.ClientSize.Width - 24;
        return w < 200 ? 200 : w;
    }

    // Apply a greyed-out flip to the control that is ALREADY there — never by recreating it.
    // Everything CreateControlFor bakes in from el.Disabled is re-derived here: the ", dimmed" label
    // and AccessibleName, the field's ReadOnly/description, the checkbox's AutoCheck, and the button's
    // measured width. Enabled is never touched on either path: a WinForms Enabled = false drops the
    // control from the tab order, so the pilot would never learn it exists. The activation refusal
    // needs no patching — the handlers read r.Disabled live (see CreateControlFor).
    private void ApplyDisabledInPlace(EFBElement el, RenderedControl r)
    {
        if (r.Disabled == el.Disabled) return;
        r.Disabled = el.Disabled;
        bool dim = el.Disabled;

        if (r.Control is CheckBox cb)
        {
            string b = CheckBoxLabel(el);
            cb.Text = dim ? b + DimmedSuffix : b;
            cb.AccessibleName = dim ? b + DimmedSuffix : el.Text;
            // With AutoCheck off, Space raises Click without flipping the box, which is what lets the
            // dimmed refusal answer instead of the control silently changing state.
            cb.AutoCheck = !dim;
            return;
        }

        if (r.Control is Button btn)
        {
            string text = dim ? ButtonLabel(el) + DimmedSuffix : ButtonLabel(el);
            btn.Text = text;
            btn.AccessibleName = text;
            // Width only — the height stays 30 either way, so the absolute y positions
            // RebuildControls laid out do not move.
            btn.Width = Math.Min(InnerWidth(), Math.Max(120, TextRenderer.MeasureText(text, Font).Width + 32));
            return;
        }

        if (r.Control is Panel panel)
        {
            foreach (Control child in panel.Controls)
            {
                if (child is Label cap)
                    cap.Text = dim ? FieldCaption(el) + DimmedSuffix : FieldCaption(el);
                else if (child is TextBox f)
                {
                    f.AccessibleName = dim ? FieldLabel(el) + DimmedSuffix : el.Text;
                    f.AccessibleDescription = dim ? "" : "Type a value and press Enter to set it.";
                    // Read-only, never Enabled = false — same tab-order reason as above.
                    f.ReadOnly = dim;
                }
            }
        }
    }

    private void UpdateControlsInPlace()
    {
        _suppressControlEvents = true;
        try
        {
            foreach (var el in _elements)
            {
                if (!_rendered.TryGetValue(el.Index, out var r)) continue;
                // The agent re-stamps idx every scrape: the same control may carry a new one, as the
                // browser shell's patchEl keeps its data-idx current.
                r.AgentIdx = el.AgentIdx;
                ApplyDisabledInPlace(el, r);
                if (r.Control is CheckBox cb)
                {
                    bool want = el.Value == "true";
                    if (cb.Checked != want) cb.Checked = want;
                }
                else if (r.Control is TextBox tb)
                {
                    if (!tb.Focused && tb.Text != el.Value) tb.Text = el.Value;
                }
                else if (r.Control is Panel panel)
                {
                    // "text"/"select" elements render as a label+TextBox CONTAINER —
                    // the rendered map stores the Panel, so the TextBox arm above never
                    // matched and list-mode field values froze at first render.
                    foreach (Control child in panel.Controls)
                    {
                        if (child is TextBox inner)
                        {
                            if (!inner.Focused && inner.Text != el.Value) inner.Text = el.Value;
                            break;
                        }
                    }
                }
            }
        }
        finally { _suppressControlEvents = false; }
    }

    private void RebuildControls(string signature)
    {
        // The control the pilot is on, by what it shows, and the rows around it. A rebuild that only
        // shifted the rows (a flyPad notice listed or gone above it) puts the focus back on that same
        // control; one that removed it puts the focus where it stood (FocusRowAfterRebuild).
        var oldRows = _rendered.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
        int focusedAt = oldRows.FindIndex(r => r.Control.ContainsFocus);

        _contentPanel.SuspendLayout();
        var stale = _contentPanel.Controls.Cast<Control>().ToList();
        _contentPanel.Controls.Clear();
        // Clear() only detaches: a removed control keeps its window handle until it is disposed.
        foreach (var gone in stale) gone.Dispose();
        _rendered.Clear();

        int y = 8;
        int tabIndex = 0;
        int innerWidth = InnerWidth();
        var seen = new Dictionary<string, int>();

        foreach (var el in _elements)
        {
            // The record is created FIRST so the control's own event handlers can close over it and
            // read r.Disabled LIVE — ApplyDisabledInPlace flips that flag without recreating the
            // control, and a handler that captured the build-time bool would keep answering for a
            // state the control left polls ago.
            var r = new RenderedControl { Disabled = el.Disabled, AgentIdx = el.AgentIdx };
            Control c = CreateControlFor(el, innerWidth, r);
            r.Control = c;
            string id = (string.IsNullOrEmpty(el.Key) ? "t:" + el.Text : "k:" + el.Key) + "|" + el.ControlType + "|" + el.Clickable;
            r.Identity = id + "#" + (seen[id] = seen.GetValueOrDefault(id) + 1);
            c.Location = new Point(8, y);
            c.TabIndex = tabIndex++;
            _contentPanel.Controls.Add(c);
            _rendered[el.Index] = r;
            y += c.Height + 6;
        }

        _contentPanel.ResumeLayout(true);
        _lastStructureSignature = signature;
        if (focusedAt >= 0) RestoreListFocus(oldRows, focusedAt);
    }

    // After a rebuild, put the focus where FocusRowAfterRebuild says, as the browser shell does.
    private void RestoreListFocus(List<RenderedControl> oldRows, int focusedAt)
    {
        var rows = _rendered.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
        var targets = rows.Select(r => ListFocusTarget(r.Control)).ToList();
        int at = FocusRowAfterRebuild(oldRows.Select(r => r.Identity).ToList(), focusedAt, oldRows[focusedAt].AgentIdx,
            rows.Select(r => r.Identity).ToList(), rows.Select(r => r.AgentIdx).ToList(), targets.Select(t => t != null).ToList());
        if (at >= 0) targets[at]!.Focus();
    }

    /// <summary>The new row that gets the focus after a list rebuild, or -1. The row showing what
    /// the focused one showed; when it is gone, the first control after the nearest row before it
    /// that stayed, else the nearest one before. When no row before it stayed, rows new at the top
    /// (a flyPad notice listed in the same push) are not its place: the control rebuilt there keeps
    /// its agent idx; else the first control from the next row that stayed. Rows are compared by
    /// RenderedControl.Identity. Internal for the tests.</summary>
    internal static int FocusRowAfterRebuild(IReadOnlyList<string> oldIds, int focusedAt, int focusedIdx,
        IReadOnlyList<string> newIds, IReadOnlyList<int> newIdx, IReadOnlyList<bool> focusable)
    {
        var newAt = new Dictionary<string, int>();
        for (int i = 0; i < newIds.Count; i++) newAt.TryAdd(newIds[i], i);
        int Forward(int from) { for (int i = from; i < focusable.Count; i++) if (focusable[i]) return i; return -1; }
        int Back(int from) { for (int i = from; i >= 0; i--) if (focusable[i]) return i; return -1; }

        if (newAt.TryGetValue(oldIds[focusedAt], out int same) && focusable[same]) return same;
        for (int b = focusedAt - 1; b >= 0; b--)
        {
            if (!newAt.TryGetValue(oldIds[b], out int anchor)) continue;
            int after = Forward(anchor + 1);
            return after >= 0 ? after : Back(anchor);
        }
        int right = -1;
        for (int a = focusedAt + 1; a < oldIds.Count && right < 0; a++)
            if (newAt.TryGetValue(oldIds[a], out int at)) right = at;
        int end = right < 0 ? newIds.Count : right;
        var oldSet = new HashSet<string>(oldIds);
        if (focusedIdx != 0)
            for (int i = 0; i < end; i++)
                if (focusable[i] && newIdx[i] == focusedIdx && !oldSet.Contains(newIds[i])) return i;
        int next = Forward(right < 0 ? 0 : right);
        return next >= 0 ? next : Back(end - 1);
    }

    // The control a list row hands the focus to: a Button or CheckBox row itself, else a field
    // container's TextBox, and only while it can take the focus; null for a Label. FocusContent and
    // the rebuild's RestoreListFocus both pick by this one rule.
    private static Control? ListFocusTarget(Control row)
    {
        Control? c = row is Button or CheckBox or TextBox ? row : row.Controls.OfType<TextBox>().FirstOrDefault();
        return c is { CanSelect: true } ? c : null;
    }

    // What a dimmed control says when the pilot activates it, the same word the browser shell's
    // onActivate uses. The press did nothing, so this is an error condition and is spoken; the press
    // itself is never announced.
    private void AnnounceUnavailable() => _announcer.Announce("Unavailable");

    private Control CreateControlFor(EFBElement el, int width, RenderedControl r)
    {
        if (el.ControlType is "checkbox" or "radio")
        {
            string cbText = CheckBoxLabel(el);
            bool cbDisabled = el.Disabled;
            var cb = new CheckBox
            {
                Text = cbDisabled ? cbText + DimmedSuffix : cbText,
                Checked = el.Value == "true",
                AutoSize = false,
                Size = new Size(width, 24),
                AccessibleName = cbDisabled ? cbText + DimmedSuffix : el.Text,
                // A greyed-out box stays in the tab order. Enabled = false would drop it from Tab, and
                // the pilot would never learn it exists. It never flips itself either: with AutoCheck
                // off, Space only raises Click, which is answered below the way the browser shell
                // answers a dimmed control.
                AutoCheck = !cbDisabled
            };
            // r.AgentIdx: the stamped agent idx click/set look up, read LIVE (UpdateControlsInPlace keeps it current).
            // Attached unconditionally and gated on the LIVE flag: the control survives a disabled
            // flip now, so whether it refuses cannot be decided once at build time.
            cb.Click += (_, _) => { if (r.Disabled) AnnounceUnavailable(); };
            cb.CheckedChanged += (_, _) =>
            {
                if (_suppressControlEvents || r.Disabled) return;
                _bridgeServer.EnqueueCommand("set_element_value", new Dictionary<string, string>
                {
                    ["index"] = r.AgentIdx.ToString(),
                    ["value"] = cb.Checked ? "true" : "false",
                    ["controlType"] = "checkbox"
                });
            };
            return cb;
        }

        // A radio group falls back to a choice field here, as a select does: typing a choice and
        // Enter posts one set, so this list mode needs no settle of its own.
        if (el.ControlType is "text" or "select" or "radiogroup")
        {
            var container = new Panel { Size = new Size(width, 46), AccessibleRole = AccessibleRole.Grouping };
            string fieldText = FieldLabel(el);
            bool fieldDisabled = el.Disabled;
            var label = new Label
            {
                Text = FieldCaption(el) + (fieldDisabled ? DimmedSuffix : ""),
                Location = new Point(0, 0),
                AutoSize = true
            };
            var tb = new TextBox
            {
                Text = el.Value,
                Location = new Point(0, 20),
                Size = new Size(width - 4, 23),
                AccessibleName = fieldDisabled ? fieldText + DimmedSuffix : el.Text,
                AccessibleDescription = fieldDisabled ? "" : "Type a value and press Enter to set it.",
                // Read-only, never Enabled = false: a disabled TextBox leaves the tab order, so the pilot
                // could not reach the field to hear its value, or that it is greyed out.
                ReadOnly = fieldDisabled,
                UseSystemPasswordChar = el.Masked
            };
            // r.AgentIdx: the stamped agent idx click/set look up, read LIVE (UpdateControlsInPlace keeps it current).
            string controlType = el.ControlType!;
            string fieldName = el.Text;
            tb.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Return)
                {
                    if (r.Disabled)   // live flag — see the checkbox note above
                    {
                        AnnounceUnavailable();
                        e.Handled = true; e.SuppressKeyPress = true;
                        return;
                    }
                    _bridgeServer.EnqueueCommand("set_element_value", new Dictionary<string, string>
                    {
                        ["index"] = r.AgentIdx.ToString(),
                        ["value"] = tb.Text,
                        ["controlType"] = controlType
                    });
                    _announcer.Announce("Set " + (string.IsNullOrEmpty(fieldName) ? "field" : fieldName) + " to " + tb.Text);
                    e.Handled = true; e.SuppressKeyPress = true;
                }
            };
            container.Controls.Add(label);
            container.Controls.Add(tb);
            return container;
        }

        if (el.Tag is "h1" or "h2" or "h3" or "h4")
        {
            return new Label
            {
                Text = el.Text,
                Font = new Font(Font.FontFamily, Font.Size + 1.5f, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(width, 24),
                AccessibleName = el.Text,
                AccessibleRole = AccessibleRole.StaticText
            };
        }

        if (el.Clickable || el.Tag == "button" || el.Role == "button" || el.Tag == "a")
        {
            string text = ButtonLabel(el);
            bool btnDisabled = el.Disabled;
            if (btnDisabled) text += DimmedSuffix;
            var btn = new Button
            {
                Text = text,
                AutoSize = false,
                Size = new Size(Math.Min(width, Math.Max(120, TextRenderer.MeasureText(text, Font).Width + 32)), 30),
                TextAlign = ContentAlignment.MiddleLeft,
                AccessibleName = text
            };
            // r.AgentIdx: the stamped agent idx click/set look up, read LIVE (UpdateControlsInPlace keeps it current).
            btn.Click += (_, _) =>
            {
                // The browser shell's onActivate rule: a dimmed control answers "Unavailable" and posts
                // nothing. This fallback used to press straight through it, and the MD-11 reader's own
                // refusal was then the only thing between the pilot and a locked EFB page.
                if (r.Disabled) { AnnounceUnavailable(); return; }   // live flag — see the checkbox note
                _bridgeServer.EnqueueCommand("click_display_element",
                    new Dictionary<string, string> { ["index"] = r.AgentIdx.ToString() });
                var t = new System.Windows.Forms.Timer { Interval = 450 };
                t.Tick += (_, _) =>
                {
                    t.Stop(); t.Dispose();
                    _bridgeServer.EnqueueCommand("get_display_elements");
                };
                t.Start();
            };
            return btn;
        }

        return new Label
        {
            Text = el.Text,
            AutoSize = false,
            Size = new Size(width, 22),
            AccessibleName = el.Text,
            AccessibleRole = AccessibleRole.StaticText
        };
    }

    private void FocusContent()
    {
        if (_useBrowser && !_webViewFailed) { _webView.Focus(); return; }
        foreach (Control c in _contentPanel.Controls)
            if (ListFocusTarget(c) is { } target) { target.Focus(); return; }
        _contentPanel.Focus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _bridgeServer.StateUpdated -= OnBridgeStateUpdated;
            _statusTimer?.Stop();
            _statusTimer?.Dispose();
            // Unsubscribe the WebView2 message handler before disposing so a
            // late message can't fire against a half-disposed form.
            try { if (_webView?.CoreWebView2 != null) { _webView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived; _webView.CoreWebView2.ProcessFailed -= OnWebViewProcessFailed; _webView.CoreWebView2.NavigationCompleted -= OnWebViewNavigationCompleted; } } catch { }
            _webView?.Dispose();
        }
        base.Dispose(disposing);
    }

    private class RenderedControl
    {
        public Control Control = null!;
        // The disabled state this control is CURRENTLY rendering, and the live flag its own event
        // handlers read. Mutated by ApplyDisabledInPlace, never by a rebuild.
        public bool Disabled;
        // What the control shows (its key, else its label, its type and its occurrence): how a rebuild
        // finds the control the pilot was on (RestoreListFocus).
        public string Identity = "";
        // The agent's stamped idx its handlers post, kept current by UpdateControlsInPlace: the agent
        // re-stamps idx every scrape, and a repeated flyPad notice's Dismiss carries a new one.
        public int AgentIdx;
    }

    private class EFBElement
    {
        public int Index;        // list position (stable dict / control key)
        public int AgentIdx;     // agent's stamped data-fbw-efb-idx (for click/set)
        public string Text = "";
        public string Tag = "";
        public string Role = "";
        public string Value = "";
        public string? ControlType;
        public bool Clickable;
        public string Kind = "";
        public int Level;
        public string Live = "";
        public bool Disabled;
        public bool AnnounceChange;   // agent opt-in: speak this control's post-press label change (MD-11 stepper arrows + tiles)
        public string Key = "";       // agent-stamped reconcile key for a control whose LABEL carries changing state; "" = key by label
        public string Commit = "";    // agent opt-in: "enter" makes a text box post its set only on Enter ("" = on change, as before)
        public string CommitHint = ""; // agent opt-in: an Enter-only box's spoken hint ("" = the tablet's "Press Enter to type it on the tablet.")
        public bool Masked;           // agent opt-in: the device shows this box's value masked, so the window masks it too
        public string[]? Options;
        public double? Min;      // range (slider) bounds for controlType "range"
        public double? Max;
        public double? Step;
    }

    private static double? ParseInv(string s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    // Fill the {{TITLE}} (document title) and {{NOUN}} (in-page heading) placeholders in PageHtml
    // with this form's per-aircraft strings. {{NOUN}} appears in BOTH HTML text and JS single-quoted
    // string literals, so the substituted value is sanitized of characters dangerous to either
    // context (controlled internal labels never contain them, but never trust a literal into markup).
    private string BuildPageHtml() =>
        PageHtml.Replace("{{TITLE}}", SanitizeForMarkup(_windowTitle))
                .Replace("{{NOUN}}", SanitizeForMarkup(_deviceLabel));

    private static string SanitizeForMarkup(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
            if (c != '<' && c != '>' && c != '&' && c != '"' && c != '\'' && c != '\\' && c != '`' && c != '\r' && c != '\n')
                sb.Append(c);
        return sb.ToString();
    }

    // ---- the semantic HTML document hosted in WebView2 --------------------
    //
    // window.__render({page, items}) rebuilds the body as real HTML so the
    // screen reader gets native browse mode. Interactions post back to C#
    // through window.chrome.webview.postMessage. Focus is preserved across
    // re-renders by remembering the focused element's data-idx (and caret).
    private const string PageHtml = @"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<title>{{TITLE}}</title>
<style>
  body { font-family: 'Segoe UI', Tahoma, sans-serif; margin: 0; padding: 10px; background: #14141f; color: #eee; }
  h1 { font-size: 20px; margin: 0 0 4px 0; color: #fff; }
  h2 { font-size: 17px; margin: 12px 0 4px 0; color: #cfe3ff; }
  h3 { font-size: 15px; margin: 10px 0 4px 0; color: #cfe3ff; }
  h4, h5, h6 { font-size: 14px; margin: 8px 0 4px 0; color: #cfe3ff; }
  p.txt { margin: 3px 0; color: #ddd; }
  .pre { font-family: Consolas, 'Courier New', monospace; white-space: pre; margin: 0; }
  a.lnk { display: inline-block; margin: 4px 0; color: #7fbfff; }
  a.lnk:focus, button.btn:focus, input:focus, select:focus { outline: 3px solid #FFD700; }
  button.btn { display: block; width: 100%; text-align: left; padding: 8px 12px; margin: 4px 0; border: 1px solid #445; border-radius: 6px; cursor: pointer; font-size: 14px; background: #0e4d92; color: #fff; font-family: inherit; }
  button.btn[data-disabled=""true""] { background: #333; color: #999; cursor: default; }
  label.fld { display: block; margin: 8px 0; color: #cfe3ff; font-size: 14px; }
  input.in, select.sel { display: block; width: 92%; padding: 6px 8px; margin-top: 2px; border: 1px solid #555; border-radius: 4px; background: #1a1a30; color: #eee; font-size: 14px; font-family: inherit; }
  label.chk { display: block; margin: 8px 0; color: #ddd; font-size: 14px; cursor: pointer; }
  label.chk input { width: 18px; height: 18px; margin-right: 8px; vertical-align: middle; }
  fieldset.rg { margin: 8px 0; padding: 4px 10px; border: 1px solid #445; border-radius: 6px; color: #cfe3ff; font-size: 14px; }
  fieldset.rg label { display: block; margin: 4px 0; color: #ddd; cursor: pointer; }
  fieldset.rg input { width: 18px; height: 18px; margin-right: 8px; vertical-align: middle; }
  #live { position: absolute; left: -9999px; }
</style>
</head>
<body>
<div id=""live"" aria-live=""polite""></div>
<main id=""content"">
  <h1 id=""pgttl"" tabindex=""-1"">{{NOUN}}</h1>
  <div id=""list""><p class=""txt"">Waiting for the {{NOUN}}…</p></div>
</main>
<script>
  var lastPage = '';
  var renderedPage = null;   // last page whose list was built; drives teardown-on-page-change
  function post(obj) {
    try { window.chrome.webview.postMessage(JSON.stringify(obj)); } catch (e) {}
  }
  function announce(msg) {
    var l = document.getElementById('live');
    l.textContent = '';
    setTimeout(function () { l.textContent = msg; }, 30);
  }
  function setText(node, t) { t = t || ''; if (node.textContent !== t) node.textContent = t; }
  // The waiting line, until the first render replaces it (the window's status tick sends it: the
  // sim keeps refusing the connection, or the plain line again once it stops).
  window.__setWaiting = function (t) {
    if (renderedPage !== null) return;
    var p = document.querySelector('#list p.txt');
    if (p) setText(p, t);
  };

  // Classify an element to its rendered node TYPE — used to build AND to key.
  function rk(it) {
    var ct = it.controlType || '';
    if (ct === 'pre') return 'pre';
    if (ct === 'range') return 'rng';
    if (ct === 'checkbox') return 'cb';
    if (ct === 'radiogroup' && it.options && it.options.length) return 'rg';
    if (ct === 'select' && it.options && it.options.length) return 'sel';
    if (ct === 'text' || ct === 'select') return 'in';
    if (it.level >= 1 && it.level <= 6) return 'h' + it.level;
    if (it.clickable || it.kind === 'button' || it.kind === 'tab' || it.tag === 'button') return 'btn';
    if (it.kind === 'link' || it.tag === 'a') return 'lnk';
    return 'p';
  }
  // CONTENT key, NOT the scrape idx. The agent re-stamps data-idx from 1 in DOM
  // order on EVERY scrape, so an idx key cross-patches controls across pages and
  // across same-named sub-tabs. Keying by rendered-type + label keeps a node stable
  // across same-page polls (values are patched in place) while a sub-tab/page switch
  // cleanly swaps controls. The live data-idx for click/set is patched in place.
  // Strip the DYNAMIC state suffixes the agent appends -- (active) / (called) /
  // (selected) / (current page) / (expanded) / (collapsed) and the colon
  // placed/not-placed markers -- from the
  // reconcile key, so a control whose state changes (a door tile activated, a rate
  // option selected) maps to the SAME node and is patched IN PLACE rather than
  // destroyed + rebuilt. Rebuilding moved the screen-reader focus off the control
  // the user just activated. The visible label still updates via patchEl; only the
  // key is stabilised.
  function baseLabel(t) {
    return (t || '')
      .replace(/\s*\((active|called|selected|current page|expanded|collapsed)\)\s*$/i, '')
      .replace(/:\s*(placed|not placed)\s*$/i, '');
  }
  // A label whose changing state no suffix rule can name carries an EXPLICIT key instead. The agent
  // that knows which part of the label is state stamps it, and the key wins over the label: the
  // MD-11 reader keys 'GPU: Connect' / 'GPU: Disconnect' as 'tile:GPU', and 'Runway next (now 06L)'
  // as 'step-next:Runway'. Never go back to a TEXT heuristic for that. An after-colon strip here once
  // keyed the flyPad ATC page's 'UNICOM 122.800: Set Active' and 'UNICOM 122.800: Set Standby' both as
  // 'UNICOM 122.800', held apart only by DOM order, so a re-sort patched one button's label onto the
  // other's node. With no key, the rule above applies unchanged, so every other agent keeps its keys.
  function keyOf(it) { return (typeof it.key === 'string' && it.key) ? rk(it) + '|k:' + it.key : rk(it) + '|' + baseLabel(it.text || ''); }

  // The control the pilot activated last, and when: a label that changes on THAT node within
  // a few seconds is the outcome of their own press (a stepper moving to the next runway), and
  // is spoken — a value patched silently into a focused button is a change nobody hears.
  var lastClick = { node: null, at: 0 };
  function onActivate(e) {
    var idx = this.getAttribute('data-idx');
    if (this.getAttribute('data-disabled') === 'true') { announce('Unavailable'); return; }
    announce('Activating ' + (this.textContent || ''));
    lastClick.node = this; lastClick.at = Date.now();
    post({ type: 'click', idx: idx });
  }

  // A radio group (controlType 'radiogroup', opt-in: only the agents that stamp it get one): one
  // fieldset, one radio per option. A browser moves the checked radio with the arrow keys in focus
  // mode and fires 'change' on every step, so the set is posted only once the pilot has stopped on a
  // choice for RG_SETTLE_MS, and not at all when they come back to the value the device already
  // holds (fs._val). Without that, arrowing past 'Imperial' would switch the device's units on the way.
  var RG_SETTLE_MS = 400, rgSeq = 0;
  function rgChanged(fs, value) {
    if (fs._timer) clearTimeout(fs._timer);
    fs._pending = value;
    fs._timer = setTimeout(function () {
      fs._timer = null;
      var v = fs._pending; fs._pending = null;
      if (v === null || v === fs._val) return;
      post({ type: 'set', idx: fs.getAttribute('data-idx'), value: v, controlType: 'radiogroup' });
    }, RG_SETTLE_MS);
  }
  function fillRadios(fs, it) {
    var old = fs.querySelectorAll('label');
    for (var i = 0; i < old.length; i++) fs.removeChild(old[i]);
    var name = 'rg' + (++rgSeq), opts = it.options || [];
    for (var o = 0; o < opts.length; o++) {
      var lab = document.createElement('label');
      var r = document.createElement('input'); r.type = 'radio'; r.name = name; r.value = opts[o];
      r.checked = opts[o] === (it.value || ''); if (it.disabled) r.disabled = true;
      r.addEventListener('change', function () { if (this.checked) rgChanged(fs, this.value); });
      lab.appendChild(r); lab.appendChild(document.createTextNode(' ' + opts[o]));
      fs.appendChild(lab);
    }
  }

  // Build a fresh node for an element.
  function buildEl(it) {
    var type = rk(it), text = it.text || '';
    if (type === 'rg') {
      var fs = document.createElement('fieldset'); fs.className = 'rg';
      var lg = document.createElement('legend'); lg.textContent = text || 'Choice'; fs.appendChild(lg);
      fs.setAttribute('data-idx', String(it.idx));
      fs._val = it.value || ''; fs._timer = null; fs._pending = null;
      fillRadios(fs, it);
      return fs;
    }
    if (type === 'cb') {
      var lab = document.createElement('label'); lab.className = 'chk';
      var cb = document.createElement('input'); cb.type = 'checkbox';
      cb.checked = it.value === 'true'; if (it.disabled) cb.disabled = true;
      cb.setAttribute('data-idx', String(it.idx));
      cb.addEventListener('change', function () { post({ type: 'set', idx: this.getAttribute('data-idx'), value: String(this.checked), controlType: 'checkbox' }); });
      lab.appendChild(cb); lab.appendChild(document.createTextNode(' ' + (text || '(checkbox)')));
      return lab;
    }
    if (type === 'sel') {
      var sl = document.createElement('label'); sl.className = 'fld';
      var sp = document.createElement('span'); sp.textContent = (text || 'Choice') + ': '; sl.appendChild(sp);
      var sel = document.createElement('select'); sel.className = 'sel';
      sel.setAttribute('data-idx', String(it.idx)); sel.setAttribute('aria-label', text || 'Choice');
      if (it.disabled) sel.disabled = true;
      var opts = it.options || [];
      for (var o = 0; o < opts.length; o++) { var op = document.createElement('option'); op.value = opts[o]; op.textContent = opts[o]; if (opts[o] === it.value) op.selected = true; sel.appendChild(op); }
      sel.addEventListener('change', function () { post({ type: 'set', idx: this.getAttribute('data-idx'), value: this.value, controlType: 'select' }); });
      sl.appendChild(sel); return sl;
    }
    if (type === 'rng') {
      var rl = document.createElement('label'); rl.className = 'fld';
      var rsp = document.createElement('span'); rsp.textContent = (text || 'Slider') + ': '; rl.appendChild(rsp);
      var rg = document.createElement('input'); rg.type = 'range'; rg.className = 'in';
      if (it.min != null) rg.min = it.min;
      if (it.max != null) rg.max = it.max;
      if (it.step != null) rg.step = it.step;
      rg.value = it.value || (it.min != null ? it.min : 0);
      rg.setAttribute('data-idx', String(it.idx)); rg.setAttribute('aria-label', text || 'Slider');
      if (it.disabled) rg.disabled = true;
      rg.addEventListener('change', function () { post({ type: 'set', idx: this.getAttribute('data-idx'), value: this.value, controlType: 'range' }); });
      rl.appendChild(rg); return rl;
    }
    if (type === 'in') {
      var fl = document.createElement('label'); fl.className = 'fld';
      var sp2 = document.createElement('span'); sp2.textContent = (text || 'Field') + ': '; fl.appendChild(sp2);
      // masked (opt-in): the device shows this value only masked (the C680 SimBrief ID, ACARS keys).
      var inp = document.createElement('input'); inp.type = it.masked === true ? 'password' : 'text'; inp.className = 'in';
      inp.value = it.value || ''; if (it.disabled) inp.disabled = true;
      inp.setAttribute('data-idx', String(it.idx)); inp.setAttribute('aria-label', text || 'Field');
      function commit() { post({ type: 'set', idx: inp.getAttribute('data-idx'), value: inp.value, controlType: 'text' }); }
      if (it.commit === 'enter') {
        // Opt-in Enter-only box (the BlueBird 757 tablet's fields, which TYPE on the tablet's own
        // keyboard): the set posts ONLY on Enter. Leaving the box any other way puts the item's value
        // back and says '<label> not changed' once -- the one thing the screen reader cannot say.
        // inp._val is the item's latest rendered value, the tablet's own text. inp._dirty is true
        // while the box holds text the pilot typed ('input') since the shell last wrote it: only
        // that text is ever posted, so Enter never types a stale value back over the tablet's (the
        // re-review's N1), and Enter on it again after a failed typing is the pilot's retry.
        // inp._sent is true from Enter until the next keystroke, across every re-render: the
        // tablet's read-back may differ from what was typed (a box upper-cases it, drops a key, or
        // rejects it and keeps its old text). Leaving the box shows the tablet's text again, saying
        // '<label> not changed' only for typed text that Enter never sent (the runner said what
        // the tablet reads). Its accessible description says Enter types it (NVDA says it after
        // the name, role and value as the box gets the focus; the final review's M6). A reader may give
        // its own sentence (commitHint, the in-sim toolbar's Weather time); the tablet's stays the default.
        inp.setAttribute('aria-description', it.commitHint || 'Press Enter to type it on the tablet.');
        inp._val = it.value || ''; inp._sent = false; inp._dirty = false;
        inp.addEventListener('input', function () { inp._dirty = true; inp._sent = false; });
        inp.addEventListener('keydown', function (ev) {
          if (ev.key !== 'Enter') return;
          ev.preventDefault();
          if (!inp._dirty || inp.value === inp._val) return;
          inp._sent = true; commit();
        });
        inp.addEventListener('blur', function () {
          var unsent = inp._dirty && !inp._sent;
          inp._dirty = false;
          if (inp.value === inp._val) return;
          inp.value = inp._val;
          if (unsent) announce((text || 'Field') + ' not changed');
        });
      } else {
        inp.addEventListener('change', commit);
        inp.addEventListener('keydown', function (ev) { if (ev.key === 'Enter') { ev.preventDefault(); commit(); } });
      }
      fl.appendChild(inp); return fl;
    }
    if (type.charAt(0) === 'h' && type.length === 2) {
      var hd = document.createElement(type); hd.textContent = text; hd.setAttribute('data-idx', String(it.idx)); return hd;
    }
    if (type === 'btn') {
      var b = document.createElement('button'); b.className = 'btn'; b.textContent = text || '(button)';
      b.setAttribute('data-idx', String(it.idx));
      if (it.disabled) { b.setAttribute('data-disabled', 'true'); b.textContent += ', dimmed'; }
      b.addEventListener('click', onActivate);
      b.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { onActivate.call(this, e); } });
      return b;
    }
    if (type === 'lnk') {
      var a = document.createElement('a'); a.className = 'lnk'; a.href = '#'; a.textContent = text || '(link)';
      a.setAttribute('data-idx', String(it.idx));
      if (it.disabled) { a.setAttribute('data-disabled', 'true'); a.textContent += ', dimmed'; }
      a.addEventListener('click', function (e) { e.preventDefault(); onActivate.call(this, e); });
      return a;
    }
    if (type === 'pre') {
      var preEl = document.createElement('div'); preEl.className = 'pre'; preEl.textContent = text; preEl.setAttribute('data-idx', String(it.idx));
      return preEl;
    }
    var p = document.createElement('p'); p.className = 'txt'; p.textContent = text; p.setAttribute('data-idx', String(it.idx));
    if (it.live === 'assertive' || it.live === 'polite') p.setAttribute('aria-live', it.live);
    return p;
  }

  function ctrlOf(node) { if (node.matches && node.matches('[data-idx]')) return node; return node.querySelector ? node.querySelector('[data-idx]') : null; }
  // The control a list node holds that can take the focus, or null.
  function focusableIn(node) {
    var bc = node.matches('button, a, input, select') ? node : node.querySelector('button, a, input, select');
    return (bc && !bc.disabled) ? bc : null;
  }

  // Patch a reused node's mutable bits IN PLACE — never recreate it, never write to
  // the control the user is currently editing (preserves the screen-reader cursor).
  function patchEl(node, it) {
    var type = rk(it), text = it.text || '';
    var c = ctrlOf(node);
    if (!c) { setText(node, text); return; }
    if (c.dataset) c.dataset.idx = it.idx;            // keep the click/set handle current
    if (type.charAt(0) === 'h' && type.length === 2) { setText(c, text); return; }
    if (type === 'rg') {
      var lgd = c.querySelector('legend'); if (lgd) setText(lgd, text || 'Choice');
      var radios = c.querySelectorAll('input'), ropts = it.options || [];
      var rsame = radios.length === ropts.length;
      for (var q = 0; rsame && q < ropts.length; q++) if (radios[q].value !== ropts[q]) rsame = false;
      c._val = it.value || '';
      // New choices are rebuilt only while the pilot is not in the group; a choice still settling is
      // never overwritten by the device's older value.
      if (!rsame && !c.contains(document.activeElement)) { fillRadios(c, it); return; }
      for (var w = 0; w < radios.length; w++) {
        radios[w].disabled = !!it.disabled;
        if (!c._timer && radios[w].checked !== (radios[w].value === c._val)) radios[w].checked = radios[w].value === c._val;
      }
      return;
    }
    if (type === 'cb') {
      var want = it.value === 'true';
      if (document.activeElement !== c && c.checked !== want) c.checked = want;
      c.disabled = !!it.disabled;
      var tn = c.nextSibling; if (tn && tn.nodeType === 3) tn.nodeValue = ' ' + (text || '(checkbox)');
      return;
    }
    if (type === 'sel') {
      c.disabled = !!it.disabled;
      var opts = it.options || [];
      var same = c.options.length === opts.length;
      if (same) { for (var k = 0; k < opts.length; k++) { if (c.options[k].value !== opts[k]) { same = false; break; } } }
      if (!same) { c.innerHTML = ''; for (var j = 0; j < opts.length; j++) { var op = document.createElement('option'); op.value = opts[j]; op.textContent = opts[j]; c.appendChild(op); } }
      if (document.activeElement !== c && c.value !== (it.value || '')) c.value = it.value || '';
      var sp = node.querySelector('span'); if (sp) setText(sp, (text || 'Choice') + ': ');
      return;
    }
    if (type === 'rng') {
      c.disabled = !!it.disabled;
      if (it.min != null) c.min = it.min;
      if (it.max != null) c.max = it.max;
      if (it.step != null) c.step = it.step;
      if (document.activeElement !== c) { var rv = it.value || ''; if (c.value !== rv) c.value = rv; }
      var rsp2 = node.querySelector('span'); if (rsp2) setText(rsp2, (text || 'Slider') + ': ');
      return;
    }
    if (type === 'in') {
      c.disabled = !!it.disabled;
      var wantType = it.masked === true ? 'password' : 'text';
      if (c.type !== wantType && document.activeElement !== c) c.type = wantType;
      if (it.commit === 'enter' && c._val !== undefined) {
        // The tablet's latest text, put back when the pilot leaves the box; _sent and _dirty are the pilot's to change (by typing,
        // Enter, leaving), never a re-render's. Text the pilot typed in the box they are in is never written over; any other box,
        // the one they are in but have not typed in included, shows the item's value.
        var ev2 = it.value || '';
        c._val = ev2;
        if ((document.activeElement !== c || !c._dirty) && c.value !== ev2) c.value = ev2;
      }
      else if (document.activeElement !== c) { var nv = it.value || ''; if (c.value !== nv) c.value = nv; }
      var sp2 = node.querySelector('span'); if (sp2) setText(sp2, (text || 'Field') + ': ');
      return;
    }
    if (type === 'btn' || type === 'lnk') {
      var label = text || (type === 'btn' ? '(button)' : '(link)');
      if (it.disabled) { c.setAttribute('data-disabled', 'true'); label += ', dimmed'; }
      else if (c.getAttribute('data-disabled') === 'true') { c.removeAttribute('data-disabled'); }
      var before = c.textContent;
      setText(c, label);
      // The pilot's own press changed this control's label AND the agent asked for it to be spoken
      // (announceChange — the MD-11 stepper arrows and tiles, whose new '(now …)' choice or
      // 'Passenger 1L: Open' state nobody else reads): say so, once, while they are still on it.
      // Without the flag a post-press label change is the press ITSELF — a tab's '(current page)',
      // a flyPad service tile's '(called)' — which the screen reader has already spoken, so it
      // patches silently on every EFB. The flag is per-element and never a suffix match, because a
      // suffix can misfire on another agent's text while an explicit opt-in cannot. Pinned against
      // THIS string by tools/flypad-shell-test/efb-shell.test.js (it extracts PageHtml from this
      // file). The per-item 'live' hint next door cannot do this job: the shell applies aria-live to
      // <p> only, and a tile is a <button> with no static value line of its own.
      if (before !== label && it.announceChange === true && c === lastClick.node && document.activeElement === c && Date.now() - lastClick.at < 5000) announce(label);
      return;
    }
    setText(c, text);   // plain text <p>
  }

  // Keyed in-place reconciliation (adopted from Gus's A32NX flyPad). Reusing nodes
  // instead of wiping innerHTML is what stops NVDA's browse cursor resetting to the
  // top on every poll. Full teardown happens ONLY on a real page change.
  window.__render = function (payload) {
    var sig = JSON.stringify(payload);
    if (sig === window.__lastRenderSig) return;        // identical payload — nothing to do
    window.__lastRenderSig = sig;

    var page = payload.page || '';
    setText(document.getElementById('pgttl'), page ? ('{{NOUN}}: ' + page) : '{{NOUN}}');
    if (page && page !== lastPage) { announce('{{NOUN}} page: ' + page); lastPage = page; }

    var list = document.getElementById('list');
    if (page !== renderedPage) { list.innerHTML = ''; renderedPage = page; }   // page change → clean rebuild

    var els = payload.items || [];
    var focused = document.activeElement;                      // given back below if a move takes it
    var before = Array.prototype.slice.call(list.children);   // pre-render order, for focus rescue below
    var existing = {};
    for (var j = 0; j < before.length; j++) { var ck = before[j].getAttribute('data-key'); if (ck) existing[ck] = before[j]; }

    // Every item's key first, so the nodes leaving are known before anything moves.
    var keys = [], used = {}, seen = {};
    for (var n = 0; n < els.length; n++) {
      var base = keyOf(els[n]);
      var occ = (seen[base] = (seen[base] || 0) + 1);
      keys.push(base + '#' + occ);                      // disambiguate duplicate labels
      used[keys[n]] = true;
    }
    // A removed node that held focus (a flyPad notice's Dismiss button the pilot just pressed, a
    // notice that expired under the cursor) would drop focus to <body>, and the screen reader to
    // an arbitrary place: remember where it stood, between the nearest nodes before and after it
    // that stay, and the agent idx a control rebuilt in its place keeps.
    var holder = null, anchor = null, right = null, holderIdx = null;
    for (var gone in existing) { if (!used[gone] && existing[gone].contains(focused)) { holder = existing[gone]; break; } }
    if (holder) {
      var h = before.indexOf(holder), hc = ctrlOf(holder);
      for (var b = h - 1; b >= 0 && !anchor; b--) { if (used[before[b].getAttribute('data-key')]) anchor = before[b]; }
      for (var a = h + 1; a < before.length && !right; a++) { if (used[before[a].getAttribute('data-key')]) right = before[a]; }
      holderIdx = hc ? hc.getAttribute('data-idx') : null;
    }
    // Leaving nodes go BEFORE the rest is placed: while one is still in the list, every node after
    // it is out of place and moved by insertBefore, and a moved node loses the focus (a flyPad
    // notice at the top going would take the focus off whatever control the pilot is on).
    for (var gone2 in existing) { if (!used[gone2]) list.removeChild(existing[gone2]); }

    var prev = null;
    for (var m = 0; m < els.length; m++) {
      var it = els[m], key = keys[m];
      var node = existing[key];
      if (node) { patchEl(node, it); }
      else { node = buildEl(it); if (!node) continue; node.setAttribute('data-key', key); }
      var ref = prev ? prev.nextSibling : list.firstChild;
      if (node !== ref) list.insertBefore(node, ref);    // move only if out of place
      prev = node;
    }
    // Focus the first control now standing where the removed one stood (a control rebuilt in its
    // place, an unkeyed label change, takes it), else the nearest control before it, else the
    // page heading. With no node before it that stayed, nodes new at the top (a notice listed in
    // the same render) are not its place: the control rebuilt there keeps its agent idx; else the
    // first control from the next node that stayed. Mirrored by FbwEfbForm.FocusRowAfterRebuild.
    var target = null, c, p;
    if (holder && anchor) {
      for (c = anchor.nextSibling; c && !target; c = c.nextSibling) target = focusableIn(c);
      for (p = anchor; p && !target; p = p.previousSibling) target = focusableIn(p);
    } else if (holder) {
      if (holderIdx && holderIdx !== '0') {
        for (c = list.firstChild; c && c !== right && !target; c = c.nextSibling) {
          var f = focusableIn(c);
          if (f && f.getAttribute('data-idx') === holderIdx && before.indexOf(c) < 0) target = f;
        }
      }
      for (c = right || list.firstChild; c && !target; c = c.nextSibling) target = focusableIn(c);
      for (p = right ? right.previousSibling : null; p && !target; p = p.previousSibling) target = focusableIn(p);
    }
    if (holder) (target || document.getElementById('pgttl')).focus();
    // A node that stayed but was moved (a re-sort) lost the focus as insertBefore took it out:
    // give it back.
    else if (focused && focused !== document.activeElement && list.contains(focused)) focused.focus();
  };

  document.addEventListener('keydown', function (e) {
    if (e.key === 'F5') { e.preventDefault(); post({ type: 'refresh' }); }
  });
</script>
</body>
</html>";
}

