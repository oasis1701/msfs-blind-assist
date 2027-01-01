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

    /// <summary>Focus follows what a press did (the A350's OIS, FAP and EFB tablet, the owner's question 17): a press that opens another
    /// page puts focus on its title, and a pressed control rebuilt under a new label keeps focus at its place. Every other
    /// EFB keeps its own behaviour.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool FocusFollowsPress { get; init; }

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
        _statusTimer.Tick += (_, _) => { ApplyIfGateChanged(); UpdateStatusLabel(); };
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

        // A window the pilot closed says nothing (final review 3, I1): hiding it forgets the gate line said, and showing it onto a
        // closed gate applies the gate at once, so its line is said once then. A window with no gate is untouched (ApplyOnShow).
        VisibleChanged += (_, _) =>
        {
            if (!Visible) { _gateSpeech.Hidden(); return; }
            if (ApplyOnShow(Visible, ReadGate() != null)) ApplyElements();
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
        var gate = ReadGate();
        if (reallyConnected && gate != null)
            msg = gate.Said;   // nothing of a withheld page: its page name and element count stay unsaid
        else if (reallyConnected && _initialPushReceived)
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

    /// <summary>The hint of a window that names its device (MainForm passes it for the iniBuilds A350's OIS, FAP and EFB tablet,
    /// "tablet"): it names the device.</summary>
    internal static string DeviceNotConnectedHint(string noun) =>
        $"Make sure MSFS is running, the aircraft is loaded, and the {noun} is powered up.";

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
        // The agent refused a press or a set: the page changed after the newest push (only a window with RefusesStalePress gets this).
        if (e.Type == CoherentPmdgEfbClient.StalePressType)
        {
            string said = StaleSaid(e.Data);
            SafeBeginInvoke(() => _announcer.Announce(said));
            return;
        }
        // The reader's answer to a set (only from a client that gives them: SetAnswers).
        if (e.Type == CoherentPmdgEfbClient.SetAnswerType)
        {
            var answer = e.Data;
            SafeBeginInvoke(() => TakeSetAnswer(answer));
            return;
        }
        if (e.Type != StateTypeElements) return;

        _bridgeConnected = true;
        _initialPushReceived = true;

        e.Data.TryGetValue("page", out string? page);
        if (page != null) _currentPage = page;

        var parsed = ParseElements(e.Data);
        // The list this push replaces, if ApplyElements never read it: its alerts are still to be spoken.
        var replaced = _elements;
        if (!ReferenceEquals(replaced, _readElements))
            lock (_unreadAlerts)
                foreach (var old in replaced)
                    if (old.Kind == "alert") _unreadAlerts.Add((old.Kind, old.Key, old.Text));
        _elements = parsed;
        SafeBeginInvoke(ApplyElements);
    }

    // The push's flat items.{i}.{field} keys read back into elements (CoherentPmdgEfbClient.FlattenElements writes them).
    internal static List<EFBElement> ParseElements(IReadOnlyDictionary<string, string> data)
    {
        var byIndex = new SortedDictionary<int, EFBElement>();
        foreach (var kv in data)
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
                case "jump":      el.Jump = kv.Value; break;
                case "secret":    el.Secret = kv.Value == "true"; break;
                case "sensitive": el.Sensitive = kv.Value == "true"; break;
                case "pressText": el.PressText = kv.Value; break;
                case "valueNote": el.ValueNote = kv.Value; break;
                case "quietPress": el.QuietPress = kv.Value == "true"; break;
                case "commitHint": el.CommitHint = kv.Value; break;
                case "options":   el.Options = string.IsNullOrEmpty(kv.Value) ? null : kv.Value.Split(OptionSeparator); break;
                case "min":       el.Min = ParseInv(kv.Value); break;
                case "max":       el.Max = ParseInv(kv.Value); break;
                case "step":      el.Step = ParseInv(kv.Value); break;
            }
        }
        return byIndex.Values.ToList();
    }

    private void UpdateStatusLabel()
    {
        bool reallyConnected = _bridgeConnected && _bridgeServer.IsBridgeConnected;
        bool refused = !reallyConnected && Refused;   // read once: the label and the cue agree
        string desired;
        if (reallyConnected && _appliedGateKey != null)
            desired = $"{_deviceNoun} connected";
        else if (reallyConnected && _initialPushReceived)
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

    // The shell's own status tick notices a gate that closed or opened, or a where line that changed, with no push to carry it,
    // and applies it.
    private void ApplyIfGateChanged()
    {
        var gate = ReadGate();
        if (GateKey(gate) != _appliedGateKey || (gate == null && ReadWhere() != _appliedWhere)) ApplyElements();
    }

    private void ApplyElements()
    {
        // ONE answer from the gate (and the where line) for this whole apply: the views, the alerts and the speech below all follow it.
        var gate = ReadGate();
        bool gated = gate != null;
        _appliedGateKey = GateKey(gate);
        _appliedWhere = gated ? null : ReadWhere();
        _shown = gated ? GateElements(gate!) : WithWhereLine(_elements, _appliedWhere);
        _shownPage = gated ? "" : _currentPage;
        _shownGated = gated;

        _pageLabel.Text = $"Page: {(string.IsNullOrEmpty(_shownPage) ? "(unknown)" : _shownPage)}";

        // A closed gate speaks its line, once; nothing of the withheld page is read, and its alerts wait for the gate to open.
        if (gated)
        {
            // The lists pushed while the gate is closed count as seen: when it opens, only the alerts on the page then are
            // spoken, never those of every push replaced meanwhile (the unread list would keep them all).
            _readElements = _elements;
            lock (_unreadAlerts) _unreadAlerts.Clear();
            string? line = _gateSpeech.Next(gate, Visible);   // a hidden window says nothing (I1)
            if (line != null) _announcer.Announce(line);
            ShowShown();
            UpdateStatusLabel();
            return;
        }
        _gateSpeech.Next(null);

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
        var (interrupting, queued) = SplitAlerts(TakeNewAlerts(unread.Concat(elements.Select(e => (e.Kind, (string?)e.Key, e.Text))), _announcedAlerts));
        if (interrupting != null) _announcer.AnnounceImmediate(interrupting);
        // A queued toast (the A350 OIS's) honors the announcer's Suppressed, as every Announce does; an interrupting alert never did.
        if (queued != null) _announcer.Announce(queued);

        ShowShown();
        UpdateStatusLabel();
    }

    // Puts the shown list (the page, or a closed gate's line and button) in the active view.
    private void ShowShown()
    {
        if (_useBrowser && !_webViewFailed)
        {
            // The browser document carries the page name in an aria-live region,
            // so the screen reader announces page changes itself — no app TTS.
            PushToBrowser(BuildRenderJson());
        }
        else
        {
            // A hidden window with a gate (the A350's OIS and tablet only) announces no page (I1); every other window as before.
            string? pageToSay = NextListPageAnnouncement(_shownGated, _shownPage, _previousAnnouncedPage, out string previous,
                visible: Visible || GateSource?.Gate == null);
            _previousAnnouncedPage = previous;
            if (pageToSay != null) _announcer.Announce($"{_deviceLabel} page: " + pageToSay);
            string signature = StructureSignature();
            if (signature == _lastStructureSignature && _rendered.Count > 0)
                UpdateControlsInPlace();
            else
                RebuildControls(signature);
        }
    }

    /// <summary>What makes an alert the same alert from one push to the next: its key and its text
    /// (the text alone when it has no key). Internal for the tests.</summary>
    internal static string AlertIdentity(string? key, string text) =>
        string.IsNullOrEmpty(key) ? text : key + "\u001f" + text;

    /// <summary>The alerts in one push not spoken yet, in order. <paramref name="announced"/> becomes
    /// the alerts this push shows, so an alert that goes and comes back speaks again. Internal for
    /// the tests.</summary>
    internal static List<(string Text, bool Queued)> TakeNewAlerts(IEnumerable<(string Kind, string? Key, string Text)> items, HashSet<string> announced)
    {
        var present = new HashSet<string>();
        var fresh = new List<(string Text, bool Queued)>();
        foreach (var (kind, key, text) in items)
        {
            if (kind != "alert" || string.IsNullOrWhiteSpace(text)) continue;
            string id = AlertIdentity(key, text);
            if (present.Add(id) && !announced.Contains(id)) fresh.Add((text, AlertIsQueued(key)));
        }
        announced.Clear();
        announced.UnionWith(present);
        return fresh;
    }

    /// <summary>One push's new alerts as said: the interrupting ones joined into one announcement, the queued ones into another,
    /// each null when there is none. Internal for the tests.</summary>
    internal static (string? Interrupting, string? Queued) SplitAlerts(IReadOnlyList<(string Text, bool Queued)> fresh)
    {
        var interrupting = fresh.Where(a => !a.Queued).Select(a => a.Text).ToList();
        var queued = fresh.Where(a => a.Queued).Select(a => a.Text).ToList();
        return (interrupting.Count > 0 ? JoinAlerts(interrupting) : null, queued.Count > 0 ? JoinAlerts(queued) : null);
    }

    /// <summary>True for an alert said without interrupting: the A350 OIS's plain toast, keyed
    /// "ois-toast:". Every other tablet's alert, and the OIS's questions and results, interrupt.
    /// Internal for the tests.</summary>
    internal static bool AlertIsQueued(string? key) =>
        key != null && key.StartsWith("ois-toast:", StringComparison.Ordinal);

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

    private string BuildRenderJson() => RenderJson(_shownPage, _shown, FocusFollowsPress, _shownGated, RefusesStalePress, SetAnswers);

    // checkKey (RefusesStalePress): the page sends each press's and each set's item key back with it. answers (SetAnswers): the page
    // sends a ticket and a label with each set. Each flag is there only when on.
    internal static string RenderJson(string? currentPage, IEnumerable<EFBElement> elements, bool focusFollowsPress, bool gated = false,
        bool checkKey = false, bool answers = false)
    {
        var items = elements.Select(e => new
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
            jump = e.Jump,
            secret = e.Secret,
            sensitive = e.Sensitive,
            pressText = e.PressText,
            valueNote = e.ValueNote,
            quietPress = e.QuietPress,
            commitHint = e.CommitHint,
            options = e.Options,
            min = e.Min,
            max = e.Max,
            step = e.Step
        });
        var payload = new Dictionary<string, object?> { ["page"] = currentPage, ["items"] = items };
        if (focusFollowsPress) payload["focus"] = true;
        if (gated) payload["gate"] = true;
        if (checkKey) payload["checkKey"] = true;
        if (answers) payload["answers"] = true;
        return JsonSerializer.Serialize(payload);
    }

    // The send of a press and the fresh scrape after it; flyPad nav changes the route, so a scrape follows shortly.
    private void SendClick(string agentIdx, string? itemKey)
    {
        _bridgeServer.EnqueueCommand("click_display_element", PressPayload(agentIdx, KeyToSend(itemKey)));
        var tm = new System.Windows.Forms.Timer { Interval = 450 };
        tm.Tick += (_, _) => { tm.Stop(); tm.Dispose(); _bridgeServer.EnqueueCommand("get_display_elements"); };
        tm.Start();
    }

    // A press whose target vanished before it landed (a page that changed between the read and the press no longer has the item):
    // nothing is pressed, and the pilot is told. The item is told by its key: the agent numbers the items from 1 again on every full
    // read, so the same number usually exists on the new page and names another control. An item without a key is told by its number.
    internal static bool PressTargetStillListed(IEnumerable<EFBElement> newest, int agentIdx, string? itemKey) =>
        string.IsNullOrEmpty(itemKey) ? newest.Any(e => e.AgentIdx == agentIdx) : newest.Any(e => e.Key == itemKey);

    /// <summary>Opt-in (the A350's OIS, EFB tablet and FAP windows only: their agents number the items again on each full scrape, so a
    /// press or a set on an older push's number could land on another control): refuse a press or a set whose item the newest push no
    /// longer holds, and send the item's key with every other one, by which the agent finds the item on the page as it is when the
    /// press lands, or refuses it too (<see cref="CoherentPmdgEfbClient.StalePressType"/>). Off for every other window: the BlueBird
    /// 757 tablet's bridge relocates a press on an element of an older push itself, so the shell never refuses a press for any
    /// aircraft that has not opted in.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool RefusesStalePress { get; init; }

    // True when the press goes to the client: the check is off, or the item is still in the live list.
    internal static bool PressGoesOut(bool refusesStalePress, IEnumerable<EFBElement> newest, int agentIdx, string? itemKey) =>
        !refusesStalePress || PressTargetStillListed(newest, agentIdx, itemKey);

    // The item's key as a press or a set carries it: none from a window that does not check.
    private string? KeyToSend(string? itemKey) => RefusesStalePress && !string.IsNullOrEmpty(itemKey) ? itemKey : null;

    private const string StalePressSaid = "The page changed, nothing was pressed.";
    private const string StaleSetSaid = "The page changed, nothing was set.";

    /// <summary>What the pilot hears of a press or a set the agent refused (a <see cref="CoherentPmdgEfbClient.StalePressType"/> push):
    /// never a label or a value, as the set may be a secret box's. Internal for the tests.</summary>
    internal static string StaleSaid(IReadOnlyDictionary<string, string> refused) =>
        refused.TryGetValue("command", out string? command) && command == "set_element_value" ? StaleSetSaid : StalePressSaid;

    // ---- a set's answer (the sim tablet: its reader says of each set whether the tablet took it) ----------------------------

    // Whether this window's client answers its sets. Every other client's agent answers in its own way or not at all, so those
    // windows send and say what they always did.
    private bool SetAnswers => _bridgeServer is CoherentPmdgEfbClient { AnswersSets: true };

    // A set sent and not yet answered. Typed: what list mode's confirmation says was typed, null where none is due.
    private sealed record WaitingSet(string Name, string ControlType, string? Typed, bool Quiet, RenderedControl? Row);
    private readonly Dictionary<string, WaitingSet> _waitingSets = new();
    private int _listTickets;

    private void TakeSetAnswer(IReadOnlyDictionary<string, string> data)
    {
        if (!data.TryGetValue("ticket", out string? ticket) || !_waitingSets.Remove(ticket, out var set)) return;
        string outcome = data.GetValueOrDefault("outcome") ?? "";
        string? landed = data.GetValueOrDefault("landed");
        bool taken = outcome == CoherentPmdgEfbClient.SetTaken;
        if (set.Row != null) ShowSetAnswer(set.Row, ticket, taken, landed);
        else RunSetAnswerInPage(ticket, taken, landed);
        string? said = SetAnswerSaid(_deviceNoun, set.Name, set.ControlType, outcome, set.Typed, landed, set.Quiet);
        if (said != null) _announcer.Announce(said);
    }

    /// <summary>What the pilot hears of a set's answer, null for nothing. Taken: list mode's confirmation, with the value the tablet
    /// landed on where the reader tells it (a slider stops at its end or its nearest step); in the browser view that value alone, for a
    /// typed one, as the screen reader says every other change itself. Not taken, or not answered: always, by name and never with a
    /// value. Internal for the tests.</summary>
    internal static string? SetAnswerSaid(string device, string name, string controlType, string outcome, string? typed, string? landed, bool quiet)
    {
        string label = quiet ? SecretLabel(name) : string.IsNullOrWhiteSpace(name) ? "Field" : name;
        if (outcome == CoherentPmdgEfbClient.SetTaken)
        {
            if (typed != null) return FieldSetSpoken(name, string.IsNullOrEmpty(landed) || quiet ? typed : landed, quiet);
            return controlType == "text" && !quiet && !string.IsNullOrEmpty(landed) ? label + ": " + landed : null;
        }
        return outcome == CoherentPmdgEfbClient.SetRefused
            ? label + " was not changed."
            : $"The {char.ToLowerInvariant(device[0]) + device[1..]} did not answer. {label} may not have changed.";
    }

    private async void RunSetAnswerInPage(string ticket, bool taken, string? landed)
    {
        if (IsDisposed || Disposing || _webView == null || _webView.IsDisposed || !_webViewReady || _webView.CoreWebView2 == null) return;
        try
        {
            await _webView.CoreWebView2.ExecuteScriptAsync(
                $"window.__setAnswer({JsonSerializer.Serialize(ticket)}, {(taken ? "true" : "false")}, {JsonSerializer.Serialize(landed)})");
        }
        catch (Exception ex) { Log.Debug("Forms", $"set answer push failed: {ex.Message}"); }
    }

    // The page script's __setAnswer, for a list row: the tablet's own value back after a refusal, the value it landed on after a set, and
    // the row then follows the tablet until the pilot types.
    private void ShowSetAnswer(RenderedControl r, string ticket, bool taken, string? landed)
    {
        if (r.Ticket != ticket || r.Control.IsDisposed) return;
        r.Ticket = null;
        _suppressControlEvents = true;
        try
        {
            if (r.Control is CheckBox cb) { if (!taken) cb.Checked = r.Value == "true"; return; }
            r.Follow = true;
            string? show = taken ? landed : r.Value;
            if (string.IsNullOrEmpty(show) && taken) return;
            var tb = r.Control.Controls.OfType<TextBox>().FirstOrDefault();
            if (tb != null) tb.Text = show ?? "";
        }
        finally { _suppressControlEvents = false; }
    }

    // A list row's set: with its ticket where the client answers, which is then where its confirmation waits.
    private string? WaitForAnswer(RenderedControl r, string name, string controlType, string? typed, bool quiet)
    {
        if (!SetAnswers) return null;
        r.Follow = false;
        r.Ticket = "l" + ++_listTickets;
        _waitingSets[r.Ticket] = new WaitingSet(name, controlType, typed, quiet, r);
        return r.Ticket;
    }

    /// <summary>A press's payload for the client: its item's number, and its key where the window sends one. Internal for the
    /// tests.</summary>
    internal static Dictionary<string, string> PressPayload(string agentIdx, string? itemKey)
    {
        var payload = new Dictionary<string, string> { ["index"] = agentIdx };
        if (!string.IsNullOrEmpty(itemKey)) payload["key"] = itemKey;
        return payload;
    }

    // ---- the gate (IEfbGateSource): a window withholds a page nobody can see ----------------------------------------------
    // While the client's Gate answers a value, the shell shows ONLY that line and its one button, in both views, from a list of
    // its own (GateElements) that stands where the page's elements would: nothing of the page is rendered, read, pressed or
    // typed, and nothing it does is spoken. Opt-in: with no Gate, or one answering null, none of this runs. Each decision asks
    // the gate ONCE (ReadGate) and keeps that answer, because the answer can change between two calls.

    /// <summary>The agent idx the gate's button carries: no page element ever has it (the agent counts from 1).</summary>
    internal const int GateButtonIdx = -70001;

    /// <summary>What a press on an item means while a gate may be closed.</summary>
    internal enum GatePress
    {
        /// <summary>No gate: the press is handled as it always was.</summary>
        NotGated,
        /// <summary>The gate's own button: run its action, send nothing to the page.</summary>
        RunButton,
        /// <summary>A closed gate and any other item: nothing is pressed, nothing is said.</summary>
        Ignore,
    }

    /// <summary>The items a closed gate puts where the page's would be: its line (a status line, a read-only box in the list
    /// view) and, when it has button text, its one button. Internal for the tests.</summary>
    internal static List<EFBElement> GateElements(EfbGate gate)
    {
        var items = new List<EFBElement>
        {
            new() { Index = 0, AgentIdx = 0, Text = gate.Said, Value = gate.Said, Tag = "p", Kind = "text", ControlType = "status" },
        };
        if (!string.IsNullOrEmpty(gate.ButtonText))
            items.Add(new() { Index = 1, AgentIdx = GateButtonIdx, Text = gate.ButtonText, Tag = "button", Kind = "button", Clickable = true });
        return items;
    }

    /// <summary>What a press (or a typed value) on <paramref name="agentIdx"/> means under <paramref name="gate"/>.
    /// Internal for the tests.</summary>
    internal static GatePress GatePressFor(EfbGate? gate, int agentIdx)
    {
        if (gate == null) return GatePress.NotGated;
        return agentIdx == GateButtonIdx && !string.IsNullOrEmpty(gate.ButtonText) && gate.Press != null
            ? GatePress.RunButton : GatePress.Ignore;
    }

    /// <summary>Runs the gate's button action on the calling (UI) thread. An exception in it is logged and never reaches the
    /// window; false then. The pilot's own press is announced by the screen reader, so nothing is said here.
    /// Internal for the tests.</summary>
    internal static bool RunGateButton(EfbGate gate)
    {
        try { gate.Press?.Invoke(); return true; }
        catch (Exception ex) { Log.Warn("Forms", $"EFB gate button failed: {ex.Message}"); return false; }
    }

    /// <summary>Asks the gate once: null for no gate, and for a gate that throws (logged; the window then behaves as it
    /// does with no gate). Internal for the tests.</summary>
    internal static EfbGate? ReadGate(Func<EfbGate?>? gate)
    {
        if (gate == null) return null;
        try { return gate(); }
        catch (Exception ex) { Log.Warn("Forms", $"EFB gate failed: {ex.Message}"); return null; }
    }

    /// <summary>When the gate's line is spoken (CORE-7: a change the pilot did not trigger, said once): when the gate closes and
    /// when its line changes while it stays closed, never again for the same line. Closing again after an open is a new closing.
    /// Only while the window is shown (final review 3, I1: a window the pilot closed says nothing; its lines name no device):
    /// hiding it forgets the line said (<see cref="Hidden"/>), so opening it again says the gate's line as it is then, once.
    /// Internal for the tests.</summary>
    internal sealed class GateSpeech
    {
        private string? _said;
        /// <summary>The line to speak now for <paramref name="gate"/> (null when it was already spoken, the gate is open, or the
        /// window is hidden).</summary>
        public string? Next(EfbGate? gate, bool visible = true)
        {
            if (gate == null || !visible) { _said = null; return null; }
            if (gate.Said == _said) return null;
            _said = gate.Said;
            return string.IsNullOrWhiteSpace(gate.Said) ? null : gate.Said;
        }

        /// <summary>The window was hidden: nothing is remembered as said.</summary>
        public void Hidden() => _said = null;
    }

    /// <summary>Whether showing the window applies the gate again at once: only a closed gate, so its line is said once on opening
    /// (I1). An open gate, and every window with no gate, waits for its push as before. Internal for the tests.</summary>
    internal static bool ApplyOnShow(bool visible, bool gated) => visible && gated;

    /// <summary>The list view's page announcement: the page name when it is a page not announced yet, else null. A closed gate
    /// announces nothing and forgets the page announced, so the page is announced again, once, when the gate opens
    /// (<paramref name="newPrevious"/> is the memory to keep). A hidden window announces nothing and keeps its memory, so a page
    /// that changed meanwhile is announced once when it is shown (I1). Internal for the tests.</summary>
    internal static string? NextListPageAnnouncement(bool gated, string page, string previous, out string newPrevious, bool visible = true)
    {
        if (gated) { newPrevious = ""; return null; }
        if (!visible) { newPrevious = previous; return null; }
        if (!string.IsNullOrEmpty(page) && page != previous) { newPrevious = page; return page; }
        newPrevious = previous;
        return null;
    }

    /// <summary>The index the where line carries: no page element ever has it (the push counts its items from 0).</summary>
    internal const int WhereLineIndex = -70002;

    /// <summary>An open page as the shell shows it: <paramref name="where"/> (the source's <see cref="IEfbGateSource.Where"/>), when set,
    /// as a status line before the page's own elements, which stay as pushed. Internal for the tests.</summary>
    internal static List<EFBElement> WithWhereLine(List<EFBElement> page, string? where)
    {
        if (string.IsNullOrWhiteSpace(where)) return page;
        var shown = new List<EFBElement>(page.Count + 1)
        {
            new() { Index = WhereLineIndex, AgentIdx = 0, Text = where, Value = where, Tag = "p", Kind = "text", ControlType = "status" },
        };
        shown.AddRange(page);
        return shown;
    }

    /// <summary>Asks the where line once: null for none, and for one that throws (logged). Internal for the tests.</summary>
    internal static string? ReadWhere(Func<string?>? where)
    {
        if (where == null) return null;
        try { return where(); }
        catch (Exception ex) { Log.Warn("Forms", $"EFB where line failed: {ex.Message}"); return null; }
    }

    private IEfbGateSource? GateSource => _bridgeServer as IEfbGateSource;
    private EfbGate? ReadGate() => ReadGate(GateSource?.Gate);
    private string? ReadWhere() => ReadWhere(GateSource?.Where);

    // The elements, the page name and the gate behind the last ApplyElements: what the views show, so the list-view helpers and
    // the render read ONE decision, whatever the gate answers by the time they run.
    private List<EFBElement> _shown = new();
    private string _shownPage = "";
    private string? _appliedGateKey;
    private string? _appliedWhere;
    private bool _shownGated;
    private readonly GateSpeech _gateSpeech = new();

    private static string? GateKey(EfbGate? gate) => gate == null ? null : gate.Said + "\u001f" + gate.ButtonText;

    // True when a press or a typed value must go nowhere: the gate is closed and the item is not its own button. Handles the
    // gate's button itself (runs it). Asked ONCE per press.
    private bool GateHandledPress(int agentIdx)
    {
        var gate = ReadGate();
        switch (GatePressFor(gate, agentIdx))
        {
            case GatePress.RunButton: RunGateButton(gate!); return true;
            case GatePress.Ignore: return true;
            default: return false;
        }
    }

    private bool PressTargetPresent(int agentIdx, string? itemKey)
    {
        if (PressGoesOut(RefusesStalePress, _elements, agentIdx, itemKey)) return true;
        _announcer.Announce(StalePressSaid);
        return false;
    }

    // The same for a value set by a check box, a choice or a slider: false, and said, when the newest push no longer holds the item.
    private bool SetTargetPresent(int agentIdx, string? itemKey)
    {
        string? refusal = SetRefusal(false, _elements, agentIdx, "", KeyToSend(itemKey));
        if (refusal == null) return true;
        _announcer.Announce(refusal);
        return false;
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
            // The key of the item the pilot's view shows under that number, posted only when the render asked for it (checkKey).
            string? key = KeyToSend(root.TryGetProperty("key", out var ky) ? ky.GetString() : null);

            if (type == "click")
            {
                int.TryParse(idx, out int clickIdx);
                // A closed gate: its own button runs its action, any other item is withheld (nothing pressed, nothing said).
                if (GateHandledPress(clickIdx)) return;
                if (PressTargetPresent(clickIdx, key)) SendClick(idx, key);
            }
            else if (type == "set")
            {
                if (ReadGate() != null) return;   // nothing is typed into a withheld page
                string value = root.TryGetProperty("value", out var v) ? v.GetString() ?? "" : "";
                string ctype = root.TryGetProperty("controlType", out var c) ? c.GetString() ?? "" : "";
                // The page posts secret: true only for text typed into a secret box (its commit decides what goes, I2).
                bool secret = root.TryGetProperty("secret", out var sc) && sc.ValueKind == JsonValueKind.True;
                string label = root.TryGetProperty("label", out var lb) ? lb.GetString() ?? "" : "";
                int.TryParse(idx, out int setIdx);
                string? refusal = SetRefusal(secret, _elements, setIdx, label, key);
                if (refusal != null) { _announcer.Announce(refusal); return; }
                // A page that is answered (RenderJson's answers) sends a ticket with each set.
                string? ticket = SetAnswers && root.TryGetProperty("ticket", out var tk) ? tk.GetString() : null;
                if (ticket != null) _waitingSets[ticket] = new WaitingSet(label, ctype, null, secret, null);
                _bridgeServer.EnqueueCommand("set_element_value", SetPayload(idx, value, ctype, secret, key, ticket));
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
        return _shownPage + "" + string.Join("",
            _shown.Select(e => e.Index + "|" + (e.ControlType ?? "") + "|" + e.Clickable + "|" + e.Tag + "|" + e.Text + "|" + e.Secret + "|" + e.Key
                // A box turning sensitive is built again with its value-free handler, and a list's note is part of its name here.
                + "|" + e.Sensitive + "|" + e.ValueNote));
    }

    /// <summary>Whether what the window sends and says of a box stays value-free: a protected box (Secret) and an account box read
    /// in plain (Sensitive: the A350 tablet's 3rd Party boxes while its Streamer Mode is off, [A350-12]). Its set carries the
    /// secret flag and its confirmation says a length, never the text: every announcement is logged. Internal for the tests.</summary>
    internal static bool ValueFree(EFBElement el) => el.Secret || el.Sensitive;

    /// <summary>What list mode says once Enter sets a field: its new value, except a secret's (the A350 OIS's IDs under
    /// STREAMER MODE, a password; and a box that is <see cref="ValueFree"/>), whose length alone is said (review 2026-10-29,
    /// OIS I6).</summary>
    internal static string FieldSetSpoken(string fieldName, string value, bool secret)
    {
        if (!secret) return "Set " + (string.IsNullOrEmpty(fieldName) ? "field" : fieldName) + " to " + value;
        int n = value.Length;
        return "Set, hidden, " + (n == 0 ? "empty" : n == 1 ? "1 character" : n + " characters");
    }

    /// <summary>Whether a typed value goes out (final review 3, I2 with M3): a secret box (a credential; only the A350's OIS and tablet
    /// agents flag one) sends only text typed since it took the focus, never an empty one, so Enter on it untouched keeps the stored
    /// credential and a credential is never emptied by accident; any other box as before. The browser view's rule is the same
    /// (PageHtml's commit). Internal for the tests.</summary>
    internal static bool SetGoes(bool secret, bool typedSinceFocus, string text) =>
        !secret || (typedSinceFocus && text.Length > 0);

    private static readonly System.Text.RegularExpressions.Regex HiddenSuffix =
        new(@", (empty|1 character|\d+ characters)$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A secret box's label as the window names it, without the length its name carries (", 7 characters"; the name lost
    /// the word "hidden" on 2026-12-20, as a password box is already called protected), or "Field" for none. The page script's
    /// secretLabel is the same rule. Internal for the tests.</summary>
    internal static string SecretLabel(string boxName)
    {
        string label = HiddenSuffix.Replace(boxName ?? "", "");
        return string.IsNullOrWhiteSpace(label) ? "Field" : label;
    }

    /// <summary>What Enter in a secret box that sends nothing says, once (the screen reader says nothing on Enter): its label alone,
    /// never a value, never a length. Internal for the tests.</summary>
    internal static string SecretNotChanged(string boxName) => SecretLabel(boxName) + " not changed";

    /// <summary>Null when a set goes; else what the pilot is told. A secret set goes only while the newest push still holds a secret
    /// box at its index (the check a press gets, <see cref="PressTargetPresent"/>; a protected box or an account box read in plain,
    /// <see cref="ValueFree"/>, as the tablet's Streamer Mode may change between the typing and the set): else nothing is sent, and
    /// "&lt;label&gt; was not taken" names the box it was typed into, never the text (completion of final review 3, M1). A window that
    /// checks its presses (<see cref="RefusesStalePress"/>) gives the item's key: the item is then told by it, not by its number, and
    /// any other set is refused too once the newest push no longer holds its item. With no key any other set is never refused here,
    /// so every other window's sets go exactly as before. Internal for the tests.</summary>
    internal static string? SetRefusal(bool secret, IEnumerable<EFBElement> newest, int agentIdx, string boxName, string? itemKey = null)
    {
        bool keyed = !string.IsNullOrEmpty(itemKey);
        if (!secret) return !keyed || PressTargetStillListed(newest, agentIdx, itemKey) ? null : StaleSetSaid;
        return newest.Any(e => (keyed ? e.Key == itemKey : e.AgentIdx == agentIdx) && ValueFree(e)) ? null : SecretLabel(boxName) + " was not taken";
    }

    /// <summary>A set's payload for the client. A value typed into a secret box carries "secret" (decided by the box it was typed
    /// into), which the client passes to the agent so no notice of it ever quotes it (M1); a window that checks its presses adds its
    /// item's key; any other set is the payload it always was. Internal for the tests.</summary>
    internal static Dictionary<string, string> SetPayload(string agentIdx, string value, string controlType, bool secret, string? itemKey = null, string? ticket = null)
    {
        var payload = new Dictionary<string, string> { ["index"] = agentIdx, ["value"] = value, ["controlType"] = controlType };
        if (secret) payload["secret"] = "true";
        if (!string.IsNullOrEmpty(itemKey)) payload["key"] = itemKey;
        if (ticket != null) payload["ticket"] = ticket;
        return payload;
    }

    // The base (un-dimmed) label each control type shows, derived in ONE place so the build path and
    // the in-place disabled patch can never drift on what the label without ", dimmed" is.
    private static string CheckBoxLabel(EFBElement el) => string.IsNullOrEmpty(el.Text) ? "(unnamed checkbox)" : el.Text;
    // A list's value note ("armed" on a failure of the A350 tablet) is said after its value in the browser view. The list view shows
    // a list as a box of its value, which the pilot types over, so there the note stands at the end of the name, never in the box.
    private static string FieldLabel(EFBElement el) =>
        (string.IsNullOrEmpty(el.Text) ? "(unnamed field)" : el.Text) + (string.IsNullOrEmpty(el.ValueNote) ? "" : ", " + el.ValueNote);
    // An available box's accessible name: the element's own text as it always was (empty for an unnamed one), with a list's note.
    private static string FieldName(EFBElement el) => string.IsNullOrEmpty(el.ValueNote) ? el.Text : FieldLabel(el);
    private static string FieldCaption(EFBElement el) => FieldLabel(el) + (el.ControlType switch
    {
        "select" => " (choice — type a value)",
        // A slider, in the list fallback, is typed as a number between its bounds.
        "range" => SliderCaption(el.Min, el.Max),
        _ => ""
    });
    // The bounds in the invariant culture, as every decimal the pilot reads (CORE-21); internal for SimTabletSliderEntryTests.
    internal static string SliderCaption(double? min, double? max) =>
        $" (slider, {FormatBound(min, 0)} to {FormatBound(max, 100)})";
    private static string FormatBound(double? v, double fallback) =>
        (v ?? fallback).ToString(System.Globalization.CultureInfo.InvariantCulture);
    // A slider takes a number in the page's own form ("0.5"): the pilot types it in theirs ("0,5"
    // under sv-SE), read as typed input (CORE-17). False when it is no number; `sent` is then as typed.
    internal static bool TrySliderValue(string typed, out string sent)
    {
        bool ok = MSFSBlindAssist.Utils.NumberParsing.TryParseTyped(typed, out double v);
        sent = ok ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : typed;
        return ok;
    }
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
                    f.AccessibleName = dim ? FieldLabel(el) + DimmedSuffix : FieldName(el);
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
            foreach (var el in _shown)
            {
                if (!_rendered.TryGetValue(el.Index, out var r)) continue;
                // The agent re-stamps idx every scrape: the same control may carry a new one, as the
                // browser shell's patchEl keeps its data-idx current.
                r.AgentIdx = el.AgentIdx;
                r.ItemKey = el.Key;
                r.Value = el.Value;
                ApplyDisabledInPlace(el, r);
                if (r.Control is CheckBox cb)
                {
                    bool want = el.Value == "true";
                    if (cb.Checked != want) cb.Checked = want;
                }
                else if (r.Control is TextBox tb)
                {
                    if ((!tb.Focused || r.Follow) && tb.Text != el.Value) tb.Text = el.Value;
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
                            if ((!inner.Focused || r.Follow) && inner.Text != el.Value) inner.Text = el.Value;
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

        foreach (var el in _shown)
        {
            // The record is created FIRST so the control's own event handlers can close over it and
            // read r.Disabled LIVE — ApplyDisabledInPlace flips that flag without recreating the
            // control, and a handler that captured the build-time bool would keep answering for a
            // state the control left polls ago.
            var r = new RenderedControl { Disabled = el.Disabled, AgentIdx = el.AgentIdx, ItemKey = el.Key, Value = el.Value };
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
                if (_suppressControlEvents || r.Disabled || ReadGate() != null) return;
                if (!SetTargetPresent(r.AgentIdx, r.ItemKey)) return;
                _bridgeServer.EnqueueCommand("set_element_value",
                    SetPayload(r.AgentIdx.ToString(), cb.Checked ? "true" : "false", "checkbox", secret: false, KeyToSend(r.ItemKey),
                        WaitForAnswer(r, el.Text, "checkbox", null, quiet: false)));
            };
            return cb;
        }

        if (el.ControlType is "text" or "select" or "range")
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
                AccessibleName = fieldDisabled ? fieldText + DimmedSuffix : FieldName(el),
                AccessibleDescription = fieldDisabled ? "" : "Type a value and press Enter to set it.",
                // Read-only, never Enabled = false: a disabled TextBox leaves the tab order, so the pilot
                // could not reach the field to hear its value, or that it is greyed out.
                ReadOnly = fieldDisabled,
                UseSystemPasswordChar = el.Secret
            };
            // r.AgentIdx: the stamped agent idx click/set look up, read LIVE (UpdateControlsInPlace keeps it current).
            string controlType = el.ControlType!;
            string fieldName = el.Text;
            // A secret box is rebuilt when it stops being one (Secret is in StructureSignature), so this box's flag is the one its text
            // was typed under. Typed since it took the focus: the pilot's own keystrokes, never a value the window wrote.
            bool secret = el.Secret;
            // An account box read in plain (Sensitive, also in StructureSignature) shows its value and sends as any other box, an
            // empty text too; what goes to the reader and what is said of it stay value-free, as for a secret box ([A350-12]).
            bool quiet = ValueFree(el);
            bool typedSinceFocus = false;
            tb.Enter += (_, _) => typedSinceFocus = false;
            tb.TextChanged += (_, _) => { if (!_suppressControlEvents) { typedSinceFocus = true; r.Ticket = null; r.Follow = false; } };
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
                    if (ReadGate() != null)   // the gate closed under this field: nothing typed, nothing said
                    {
                        e.Handled = true; e.SuppressKeyPress = true;
                        return;
                    }
                    // A secret box untouched, or emptied: nothing goes, and "<label> not changed" is said once, as in the browser view
                    // (I2, M3). One whose box the newest push no longer holds: nothing goes, "<label> was not taken" (M1). Any other
                    // box the newest push no longer holds is refused too, in a window that checks (RefusesStalePress).
                    string? refusal = SetGoes(secret, typedSinceFocus, tb.Text)
                        ? SetRefusal(quiet, _elements, r.AgentIdx, fieldName, KeyToSend(r.ItemKey))
                        : SecretNotChanged(fieldName);
                    if (refusal != null)
                    {
                        _announcer.Announce(refusal);
                        e.Handled = true; e.SuppressKeyPress = true;
                        return;
                    }
                    string sent = tb.Text;
                    if (controlType == "range" && !TrySliderValue(tb.Text, out sent))
                    {
                        _announcer.Announce("Type a number");   // a validation error always speaks (CORE-7)
                        e.Handled = true; e.SuppressKeyPress = true;
                        return;
                    }
                    _bridgeServer.EnqueueCommand("set_element_value",
                        SetPayload(r.AgentIdx.ToString(), sent, controlType, quiet, KeyToSend(r.ItemKey),
                            WaitForAnswer(r, fieldName, controlType, tb.Text, quiet)));
                    // Where the client answers, "Set ... to ..." waits for the answer (TakeSetAnswer): it may be a refusal.
                    if (!SetAnswers) _announcer.Announce(FieldSetSpoken(fieldName, tb.Text, quiet));
                    e.Handled = true; e.SuppressKeyPress = true;
                }
            };
            container.Controls.Add(label);
            container.Controls.Add(tb);
            return container;
        }

        if (el.ControlType == "status")
        {
            // A closed gate's line: a read-only box in the tab order, never a Label (VAT-13), so the pilot reaches it with Tab.
            return new TextBox
            {
                Text = el.Value,
                ReadOnly = true,
                Size = new Size(width - 4, 23),
                AccessibleName = "Status"
            };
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
                int pressIdx = r.AgentIdx;
                if (GateHandledPress(pressIdx)) return;   // a closed gate: its button runs its action, any other press goes nowhere
                if (!PressTargetPresent(pressIdx, r.ItemKey)) return;
                SendClick(pressIdx.ToString(), r.ItemKey);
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
        // The item's own key ("" for none), which a window that checks its presses sends beside that idx.
        public string ItemKey = "";
        // The tablet's own value, as last pushed; the set waiting for its answer; and, once answered, whether the box shows the tablet's
        // value while the pilot is in it, until they type (TakeSetAnswer; only where the client answers its sets).
        public string Value = "";
        public string? Ticket;
        public bool Follow;
    }

    internal class EFBElement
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
        public string Commit = "";    // agent opt-in: "enter" applies a choice on Enter only, never at each arrow step (no reader sets it for a choice now; kept for any reader that asks), and makes a text box post its set only on Enter (the 757 tablet); "" = on change, as before
        public string CommitHint = ""; // agent opt-in: an Enter-only box's spoken hint ("" = the tablet's "Press Enter to type it on the tablet.")
        public string Jump = "";      // agent opt-in: the item key a press moves focus to (the A350 OIS, acted on by the shell); "" = none
        public bool Secret;           // agent opt-in: a field never shown or read out (the A350 OIS's IDs under STREAMER MODE, a password)
        public bool Sensitive;        // agent opt-in: an account box read in plain (the A350 tablet's, its Streamer Mode off): shown, but its sets and their confirmations stay value-free ([A350-12]); never set with Secret
        public string PressText = ""; // agent opt-in: this control's line without its hover text, said around the pilot's own press in place of the whole line (the A350 tablet); "" = the line itself
        public string ValueNote = ""; // agent opt-in: a word said after a list's value, no part of the value (the A350 tablet's failures: "armed", "active"); "" = none
        public bool QuietPress;       // agent opt-in: an on/off switch whose press the shell does not echo, its read-back says it (the A350 tablet's switches; the owner, check 69)
        public string[]? Options;
        public double? Min;     // range (slider) bounds for controlType "range"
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
  #live { position: absolute; left: -9999px; }
</style>
</head>
<body>
<div id=""live"" aria-live=""polite"" aria-atomic=""true""></div>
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
  // A press or a set of control c. In a window that checks its presses (payload.checkKey: the A350's OIS, tablet and FAP, whose
  // agents number the items again on every full read) it carries the item's key, so it never lands on another control that took the
  // number meanwhile. Every other window posts what it always did.
  var checkKey = false;
  function postFor(c, obj) { if (checkKey && c._itemKey) obj.key = c._itemKey; post(obj); }
  // A set. In a window whose reader answers each one (payload.answers: the sim tablet's) it carries a ticket and the control's name;
  // the answer comes back by that ticket (__setAnswer). Every other window posts what it always did.
  var answers = false, tickets = 0;
  function postSet(c, obj) {
    c._follow = false;
    if (answers) {
      c._ticket = obj.ticket = 'p' + (++tickets);
      if (obj.label === undefined) obj.label = (c._item && c._item.text) || '';
    }
    postFor(c, obj);
  }
  // What the pilot types since a set was sent is theirs: no answer and no render writes over it.
  function typedSince(c) { c._ticket = null; c._follow = false; }
  // The reader's answer. Refused (ok false): the control shows the tablet's own value again, though the pilot is on it and though the
  // page, unchanged, brings no new payload. Taken: a text box shows where the value landed, never a '+5' that a later Enter adds again.
  // Either way it then follows the tablet's value until the pilot changes it.
  window.__setAnswer = function (ticket, ok, landed) {
    var all = document.querySelectorAll('#list [data-idx]'), c = null;
    for (var i = 0; i < all.length && !c; i++) if (all[i]._ticket === ticket) c = all[i];
    if (!c) return;
    c._ticket = null;
    var text = c.tagName === 'INPUT' && c.type !== 'checkbox' && c.type !== 'range';
    if (ok && !text) return;
    c._follow = true;
    if (ok) { if (landed) c.value = landed; return; }
    var v = (c._item && c._item.value) || '';
    if (c.type === 'checkbox') c.checked = v === 'true'; else c.value = v;
  };
  // Whether a render leaves a control's value alone: the pilot is on it, and it is not following the tablet's (above).
  function pilotsOwn(c) { return document.activeElement === c && !c._follow; }
  function announce(msg) {
    var l = document.getElementById('live');
    l.textContent = '';
    setTimeout(function () { l.textContent = msg; }, 30);
  }
  function setText(node, t) { t = t || ''; if (node.textContent !== t) node.textContent = t; }
  // A secret box's label without the length its name carries (', 7 characters'): FbwEfbForm.SecretLabel is the same rule.
  function secretLabel(t) { return (t || '').replace(/, (empty|1 character|\d+ characters)$/, ''); }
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
  // key: the pressed node's data-key (its exact identity, '#occ' included), kept for the render that follows.
  var lastClick = { node: null, at: 0, key: null };
  // The key of the control that opened a dialog or a list, where focus comes back when it closes (payload.focus only).
  var opener = null;
  // The section button the pilot pressed (an item carrying 'jump', the A350 OIS's OFP): {key, at}, the item key of the heading
  // focus moves to and when. Any later press, a page change or 5 s clears it.
  var pendingJump = null;
  // The list node whose item key is k ('ofp:Routing'), whatever its type prefix and '#occ' suffix, or null.
  function nodeByItemKey(k) {
    var list = document.getElementById('list');
    for (var i = 0; i < list.children.length; i++) {
      var dk = list.children[i].getAttribute('data-key') || '';
      if (dk.indexOf('|k:' + k + '#') >= 0) return list.children[i];
    }
    return null;
  }
  function jumpTo(k) {
    var node = nodeByItemKey(k), c = node && ctrlOf(node);
    if (!c) return false;
    if (!c.hasAttribute('tabindex')) c.setAttribute('tabindex', '-1');
    if (document.activeElement !== c) c.focus();
    return true;
  }
  function onActivate(e) {
    var idx = this.getAttribute('data-idx');
    if (this.getAttribute('data-disabled') === 'true') { announce('Unavailable'); return; }
    // data-press: the control's line without its hover text, where the reader gives one (pressText, the A350 tablet's); else its label.
    // data-quiet-press (quietPress: the A350 tablet's on/off switches alone; the owner, check 69, ""Drop it on switches""): nothing is
    // said at the press, the read-back of the new state says it (announceChange, in patchEl). Every other control keeps the echo.
    if (this.getAttribute('data-quiet-press') !== 'true') announce('Activating ' + (this.getAttribute('data-press') || this.textContent || ''));
    lastClick.node = this; lastClick.at = Date.now();
    var owner = this.closest ? this.closest('[data-key]') : null;
    lastClick.key = owner ? owner.getAttribute('data-key') : null;
    postFor(this, { type: 'click', idx: idx });
    // Every press replaces the pending jump, so one without 'jump' clears it: a jump lasts until the next press.
    var jump = this.getAttribute('data-jump');
    pendingJump = jump ? { key: jump, at: Date.now() } : null;
    if (jump) jumpTo(jump);
  }

  // A choice's options. A value that is none of them (a group with nothing picked) is shown as '(none)', which cannot be
  // picked, never as the first option as if it were (review 2026-10-29: the A350 OIS's CABIN LIGHTING showed FULL).
  function choiceValues(opts, value) { return opts.indexOf(value) < 0 ? [value].concat(opts) : opts.slice(); }
  // What option o of a choice shows. note (valueNote: only the A350 tablet's failures give one, 'armed' or 'active') is a word said
  // after the choice's value: it is in the shown text of the option that is the value, never in an option's value, so a pick posts
  // the value alone. Without a note every option shows what it always did.
  function choiceText(vals, o, opts, value, note) {
    var t = (o === 0 && opts.indexOf(value) < 0) ? (value || '(none)') : vals[o];
    return (note && vals[o] === value) ? t + ', ' + note : t;
  }
  function fillChoice(sel, opts, value, note) {
    sel.innerHTML = '';
    var vals = choiceValues(opts, value);
    for (var o = 0; o < vals.length; o++) {
      var op = document.createElement('option'); op.value = vals[o];
      var none = o === 0 && opts.indexOf(value) < 0;
      op.textContent = choiceText(vals, o, opts, value, note);
      if (none) op.disabled = true;
      if (vals[o] === value) op.selected = true;
      sel.appendChild(op);
    }
  }

  // A choice the agent flags commit: 'enter' (no reader sets it now; the path stays for any reader that asks for it, as
  // the A350 OIS once did for options that act on the aircraft at once): WebView2's arrows change a closed select and
  // fire 'change' at each step, so a pilot listening through the options pressed each one (review 2026-10-29). Here the
  // arrows only move it; Enter applies it, and so does a mouse pick (a change no key just led to); left without Enter it
  // shows its applied value again. A choice without the flag applies as it changes.
  function armEnterChoice(sel, value) {
    sel.setAttribute('data-applied', value);
    var keyAt = 0;
    function apply() {
      if (sel.value === sel.getAttribute('data-applied')) return;
      sel.setAttribute('data-applied', sel.value);
      postSet(sel, { type: 'set', idx: sel.getAttribute('data-idx'), value: sel.value, controlType: 'select' });
    }
    sel.addEventListener('keydown', function (ev) { keyAt = Date.now(); if (ev.key === 'Enter') { ev.preventDefault(); apply(); } });
    sel.addEventListener('change', function () { if (Date.now() - keyAt > 300) apply(); });
    sel.addEventListener('blur', function () { var a = sel.getAttribute('data-applied'); if (sel.value !== a) sel.value = a; });
  }

  // Build a fresh node for an element.
  function buildEl(it) {
    var type = rk(it), text = it.text || '';
    if (type === 'cb') {
      var lab = document.createElement('label'); lab.className = 'chk';
      var cb = document.createElement('input'); cb.type = 'checkbox';
      cb.checked = it.value === 'true'; if (it.disabled) cb.disabled = true;
      cb.setAttribute('data-idx', String(it.idx));
      cb.addEventListener('change', function () { postSet(this, { type: 'set', idx: this.getAttribute('data-idx'), value: String(this.checked), controlType: 'checkbox' }); });
      lab.appendChild(cb); lab.appendChild(document.createTextNode(' ' + (text || '(checkbox)')));
      return lab;
    }
    if (type === 'sel') {
      var sl = document.createElement('label'); sl.className = 'fld';
      var sp = document.createElement('span'); sp.textContent = (text || 'Choice') + ': '; sl.appendChild(sp);
      var sel = document.createElement('select'); sel.className = 'sel';
      var byEnter = it.commit === 'enter';
      sel.setAttribute('data-idx', String(it.idx)); sel.setAttribute('aria-label', (text || 'Choice') + (byEnter ? ', Enter applies' : ''));
      if (it.disabled) sel.disabled = true;
      fillChoice(sel, it.options || [], it.value || '', it.valueNote);
      if (byEnter) armEnterChoice(sel, it.value || '');
      else sel.addEventListener('change', function () { postSet(this, { type: 'set', idx: this.getAttribute('data-idx'), value: this.value, controlType: 'select' }); });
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
      rg.addEventListener('input', function () { typedSince(this); });
      rg.addEventListener('change', function () { postSet(this, { type: 'set', idx: this.getAttribute('data-idx'), value: this.value, controlType: 'range' }); });
      rl.appendChild(rg); return rl;
    }
    if (type === 'in') {
      var fl = document.createElement('label'); fl.className = 'fld';
      var sp2 = document.createElement('span'); sp2.textContent = (text || 'Field') + ': '; fl.appendChild(sp2);
      // A secret (the A350 OIS's IDs under STREAMER MODE, a password) is a password field: never shown, never read out.
      var inp = document.createElement('input'); inp.type = it.secret ? 'password' : 'text'; inp.className = 'in';
      if (it.secret || it.sensitive) inp.setAttribute('autocomplete', 'off');
      inp.value = it.value || ''; if (it.disabled) inp.disabled = true;
      inp.setAttribute('data-idx', String(it.idx)); inp.setAttribute('aria-label', text || 'Field');
      // A secret box (the A350's OIS and tablet agents and the sim tablet's flag one) sends only text typed since it took the focus, never an empty
      // one: Enter on it untouched keeps the stored credential (FbwEfbForm.SetGoes is the list view's same rule). Text typed while the
      // box was secret stays secret through a re-render (_typedSecret) and its set says so (secret: true), so the agent never quotes
      // it. Every other box posts exactly what it did.
      // Its set also carries the label of the box it was typed into, without the length (label), so the window can say
      // '<label> was not taken' when the newest push no longer holds that box (FbwEfbForm.SetRefusal); Enter that sends nothing
      // says '<label> not changed' once (the screen reader says nothing on Enter; FbwEfbForm.SecretNotChanged is the same words).
      // A sensitive box (the A350 tablet's account boxes while its Streamer Mode is off: shown and read in plain) sends as any other
      // box does, an empty text too, but its set is a secret set all the same (flag and label), typed text staying so through a
      // re-render (_typedSensitive): no notice or confirmation of it ever quotes the text.
      inp._secret = !!it.secret; inp._sensitive = !!it.sensitive;
      inp._typed = false; inp._typedSecret = false; inp._typedSensitive = false; inp._typedLabel = '';
      inp.addEventListener('focus', function () { inp._typed = false; inp._typedSecret = false; inp._typedSensitive = false; inp._typedLabel = ''; });
      inp.addEventListener('input', function () {
        inp._typed = true;
        inp._entered = false; typedSince(inp);
        if (inp._secret && !inp._typedSecret) { inp._typedSecret = true; inp._typedLabel = secretLabel(inp.getAttribute('aria-label')); }
        if (inp._sensitive && !inp._typedSensitive) { inp._typedSensitive = true; if (!inp._typedLabel) inp._typedLabel = inp.getAttribute('aria-label') || ''; }
      });
      function isSecretSet() { return inp._secret || inp._typedSecret || inp._sensitive || inp._typedSensitive; }
      function secretHeld() { return (inp._secret || inp._typedSecret) && (!inp._typed || inp.value === ''); }
      function secretName() {
        if ((inp._typedSecret || inp._typedSensitive) && inp._typedLabel) return inp._typedLabel;
        var name = inp.getAttribute('aria-label') || '';
        return (inp._secret ? secretLabel(name) : name) || 'Field';
      }
      function notChanged() { announce(secretName() + ' not changed'); }
      function commit() {
        if (secretHeld()) return;
        var m = { type: 'set', idx: inp.getAttribute('data-idx'), value: inp.value, controlType: 'text' };
        if (isSecretSet()) { m.secret = true; m.label = secretName(); }
        postSet(inp, m);
      }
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
          if (secretHeld()) { notChanged(); return; }
          if (!inp._dirty || inp.value === inp._val) return;
          inp._sent = true; commit();
        });
        inp.addEventListener('blur', function () {
          var unsent = inp._dirty && !inp._sent;
          inp._dirty = false;
          if (inp.value === inp._val) return;
          inp.value = inp._val;
          // A secret or sensitive box says the label it has now, without the length a protected one's name carries (secretName);
          // every other box its own name, as before.
          if (unsent) { if (isSecretSet()) notChanged(); else announce((text || 'Field') + ' not changed'); }
        });
      } else {
        // One entry is one set: Enter sends it, and the 'change' the browser fires as the box is left afterwards sends nothing more
        // (_entered, until the next keystroke); '+5' on a slider moved it twice. Enter pressed again is the pilot's own word, and sends.
        inp.addEventListener('change', function () { if (!inp._entered) commit(); });
        inp.addEventListener('keydown', function (ev) { if (ev.key === 'Enter') { ev.preventDefault(); if (secretHeld()) notChanged(); else { inp._entered = true; commit(); } } });
      }
      fl.appendChild(inp); return fl;
    }
    if (type.charAt(0) === 'h' && type.length === 2) {
      var hd = document.createElement(type); hd.textContent = text; hd.setAttribute('data-idx', String(it.idx)); return hd;
    }
    if (type === 'btn') {
      var b = document.createElement('button'); b.className = 'btn'; b.textContent = text || '(button)';
      b.setAttribute('data-idx', String(it.idx));
      if (it.jump) b.setAttribute('data-jump', it.jump);
      if (it.pressText) b.setAttribute('data-press', it.pressText);
      if (it.quietPress === true) b.setAttribute('data-quiet-press', 'true');
      if (it.disabled) { b.setAttribute('data-disabled', 'true'); b.textContent += ', dimmed'; }
      b.addEventListener('click', onActivate);
      b.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { onActivate.call(this, e); } });
      return b;
    }
    if (type === 'lnk') {
      var a = document.createElement('a'); a.className = 'lnk'; a.href = '#'; a.textContent = text || '(link)';
      a.setAttribute('data-idx', String(it.idx));
      if (it.pressText) a.setAttribute('data-press', it.pressText);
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

  // A control kept on its node by its key is named by its new label, focused or not: the A350 OIS writes its result into
  // a field's label after Enter ('AIRP' becomes 'AIRP, OK'), and the screen reader says a focused control's new name
  // itself. Set only on a change, so an unchanged name raises no event.
  function setName(c, name) { if (c.getAttribute('aria-label') !== name) c.setAttribute('aria-label', name); }

  // Patch a reused node's mutable bits IN PLACE — never recreate it, never write to
  // the control the user is currently editing (preserves the screen-reader cursor).
  function patchEl(node, it) {
    var type = rk(it), text = it.text || '';
    var c = ctrlOf(node);
    if (!c) { setText(node, text); return; }
    if (c.dataset) c.dataset.idx = it.idx;            // keep the click/set handle current
    if (type.charAt(0) === 'h' && type.length === 2) { setText(c, text); return; }
    if (type === 'cb') {
      var want = it.value === 'true';
      if (!pilotsOwn(c) && c.checked !== want) c.checked = want;
      c.disabled = !!it.disabled;
      var tn = c.nextSibling; if (tn && tn.nodeType === 3) tn.nodeValue = ' ' + (text || '(checkbox)');
      return;
    }
    if (type === 'sel') {
      c.disabled = !!it.disabled;
      var opts = it.options || [], cv = it.value || '';
      var vals = choiceValues(opts, cv);
      var same = c.options.length === vals.length;
      if (same) { for (var k = 0; k < vals.length; k++) { if (c.options[k].value !== vals[k]) { same = false; break; } } }
      if (!same) {
        // New options: rebuilt, keeping the pilot's own pick while they are on the choice.
        var keep = pilotsOwn(c) && opts.indexOf(c.value) >= 0 ? c.value : null;
        fillChoice(c, opts, cv, it.valueNote);
        if (keep !== null) c.value = keep;
      }
      // The same options: each shows its text again, so a note (valueNote) follows the value, comes and goes. Written only where
      // it differs: a choice without a note is never touched.
      else for (var ot = 0; ot < vals.length; ot++) setText(c.options[ot], choiceText(vals, ot, opts, cv, it.valueNote));
      if (!pilotsOwn(c) && c.value !== cv) c.value = cv;
      if (c.hasAttribute('data-applied')) c.setAttribute('data-applied', cv);   // what the aircraft shows applied
      var sp = node.querySelector('span'); if (sp) setText(sp, (text || 'Choice') + ': ');
      setName(c, (text || 'Choice') + (c.hasAttribute('data-applied') ? ', Enter applies' : ''));
      return;
    }
    if (type === 'rng') {
      c.disabled = !!it.disabled;
      if (it.min != null) c.min = it.min;
      if (it.max != null) c.max = it.max;
      if (it.step != null) c.step = it.step;
      if (!pilotsOwn(c)) { var rv = it.value || ''; if (c.value !== rv) c.value = rv; }
      var rsp2 = node.querySelector('span'); if (rsp2) setText(rsp2, (text || 'Slider') + ': ');
      setName(c, text || 'Slider');
      return;
    }
    if (type === 'in') {
      c.disabled = !!it.disabled;
      var asType = it.secret ? 'password' : 'text'; if (c.type !== asType) c.type = asType;
      c._secret = !!it.secret; c._sensitive = !!it.sensitive;
      if ((it.secret || it.sensitive) && c.getAttribute('autocomplete') !== 'off') c.setAttribute('autocomplete', 'off');
      if (it.commit === 'enter' && c._val !== undefined) {
        // The tablet's latest text, put back when the pilot leaves the box; _sent and _dirty are the pilot's to change (by typing,
        // Enter, leaving), never a re-render's. Text the pilot typed in the box they are in is never written over; any other box,
        // the one they are in but have not typed in included, shows the item's value.
        var ev2 = it.value || '';
        c._val = ev2;
        if ((document.activeElement !== c || !c._dirty) && c.value !== ev2) c.value = ev2;
      }
      else if (!pilotsOwn(c)) { var nv = it.value || ''; if (c.value !== nv) c.value = nv; }
      var sp2 = node.querySelector('span'); if (sp2) setText(sp2, (text || 'Field') + ': ');
      setName(c, text || 'Field');
      return;
    }
    if (type === 'btn' || type === 'lnk') {
      var label = text || (type === 'btn' ? '(button)' : '(link)');
      if (it.jump) { if (c.getAttribute('data-jump') !== it.jump) c.setAttribute('data-jump', it.jump); }
      else if (c.hasAttribute('data-jump')) c.removeAttribute('data-jump');
      // What the window says of this control around the pilot's own press: its line without its hover text where the reader gives
      // one (pressText: only the A350 tablet's agent does, for a control whose line carries a tooltip), else its whole label.
      var before = c.textContent, pressBefore = c.getAttribute('data-press');
      var saidBefore = pressBefore ? pressBefore + (c.getAttribute('data-disabled') === 'true' ? ', dimmed' : '') : before;
      if (it.disabled) { c.setAttribute('data-disabled', 'true'); label += ', dimmed'; }
      else if (c.getAttribute('data-disabled') === 'true') { c.removeAttribute('data-disabled'); }
      var saidNow = it.pressText ? it.pressText + (it.disabled ? ', dimmed' : '') : label;
      if (it.pressText) { if (pressBefore !== it.pressText) c.setAttribute('data-press', it.pressText); }
      else if (pressBefore !== null) c.removeAttribute('data-press');
      if (it.quietPress === true) { if (c.getAttribute('data-quiet-press') !== 'true') c.setAttribute('data-quiet-press', 'true'); }
      else if (c.hasAttribute('data-quiet-press')) c.removeAttribute('data-quiet-press');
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
      // With a pressText (above) the name and the new state are said, never the hover text, and a press that changed the hover
      // text alone says nothing; without one saidBefore and saidNow are the two labels, so every other reader is said as before.
      if (before !== label && saidBefore !== saidNow && it.announceChange === true && c === lastClick.node && document.activeElement === c && Date.now() - lastClick.at < 5000) announce(saidNow);
      return;
    }
    setText(c, text);   // plain text <p>
  }

  // Keyed in-place reconciliation (adopted from Gus's A32NX flyPad). Reusing nodes
  // instead of wiping innerHTML is what stops NVDA's browse cursor resetting to the
  // top on every poll. Full teardown happens ONLY on a real page change.
  // A toast, a result or a warning line the OIS shows (ois-toast:, ois-result:, ois-warning:) is read where it stands and never takes the focus.
  function passive(node) { return /\|k:ois-(toast|result|warning):/.test(node.getAttribute('data-key') || ''); }
  window.__render = function (payload) {
    var sig = JSON.stringify(payload);
    if (sig === window.__lastRenderSig) return;        // identical payload — nothing to do
    window.__lastRenderSig = sig;
    checkKey = payload.checkKey === true;
    answers = payload.answers === true;

    var page = payload.page || '';
    var list = document.getElementById('list');
    // The A350's OIS and FAP ask for focus to follow what the press did (payload.focus, the owner's question 17): where the
    // pilot is in the list before this render, and whether their own press led here.
    var follow = payload.focus === true, title = document.getElementById('pgttl');
    var held = -1;
    if (follow) for (var h = 0; h < list.children.length; h++) if (list.children[h].contains(document.activeElement)) { held = h; break; }
    var pressed = follow && (held >= 0 || Date.now() - lastClick.at < 5000);
    var justPressed = follow && Date.now() - lastClick.at < 5000;
    var heldNode = held >= 0 ? list.children[held] : null, heldWasCollapsed = !!heldNode && /\(collapsed\)$/.test(heldNode.textContent);
    var alertsBefore = {};
    for (var ab = 0; ab < list.children.length; ab++) if (list.children[ab].getAttribute('data-alert') && !passive(list.children[ab])) alertsBefore[list.children[ab].getAttribute('data-key')] = true;
    // The node the pilot's own press came from, remembered before a page change rebuilds the list (a bar or tab press keeps its place).
    var pressedKey = heldNode ? heldNode.getAttribute('data-key') : justPressed ? lastClick.key : null;
    if (justPressed && lastClick.key) pressedKey = lastClick.key;
    setText(title, page ? ('{{NOUN}}: ' + page) : '{{NOUN}}');
    // A gate (payload.gate: the window withholds its page and shows a line instead) forgets the page last announced, so the
    // page is announced again, once, when the gate opens. Only a gated render does this; no other window sends the flag.
    if (payload.gate === true) lastPage = '';
    var newPage = page && page !== lastPage;
    // A press that opened another page: focus on its title, which the screen reader says once (so not the live region too).
    if (newPage && !pressed) announce('{{NOUN}} page: ' + page);
    if (newPage) lastPage = page;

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
      else { node = buildEl(it); if (!node) continue; node.setAttribute('data-key', key); if (it.kind === 'alert') node.setAttribute('data-alert', '1'); }
      var keyed = ctrlOf(node); if (keyed) { keyed._itemKey = it.key || ''; keyed._item = it; }   // postFor sends the key with a press or a set; __setAnswer puts the item's value back
      var ref = prev ? prev.nextSibling : list.firstChild;
      if (node !== ref) list.insertBefore(node, ref);    // move only if out of place
      prev = node;
    }
    // Focus following (the A350's OIS and FAP) first: a new page, a dialog or a list the press opened, and the way back
    // to its opener. Each returns once it has placed the focus; the shared focus rescue below covers the rest.
    if (newPage) opener = null;
    // A section button's press (an item with 'jump'): focus on the heading it names, and there it stays through the renders after.
    if (newPage || (pendingJump && Date.now() - pendingJump.at >= 5000)) pendingJump = null;
    if (follow && pendingJump && nodeByItemKey(pendingJump.key)) {
      var jumped = pendingJump.key; pendingJump = null;
      var ja = document.activeElement;
      if (!ja || ja === document.body || ja === lastClick.node || !list.contains(ja)) jumpTo(jumped);
      return;
    }
    // A press on the OIS's shortcut bar or a tab (ois-bar:, ois-tab:) that opens another page keeps focus on the same button
    // in the new page and says the page; any other press that opens a page puts focus on its title, said once.
    if (newPage && pressed && pressedKey && /\|k:ois-(bar|tab):/.test(pressedKey)) {
      for (var kn = 0; kn < list.children.length; kn++) {
        if (list.children[kn].getAttribute('data-key') !== pressedKey) continue;
        var kc = ctrlOf(list.children[kn]);
        if (kc && kc.focus) { announce('{{NOUN}} page: ' + page); kc.focus(); return; }
      }
    }
    if (newPage && pressed) { title.focus(); return; }
    if (follow && !newPage) {
      // A dialog the pilot's press brought up: focus on its first control; the control pressed is where it comes back.
      var dialog = null, closed = false;
      for (var na = 0; na < list.children.length; na++) {
        var ch = list.children[na];
        if (ch.getAttribute('data-alert') && !passive(ch) && !alertsBefore[ch.getAttribute('data-key')]) { dialog = ch; break; }
      }
      for (var ak in alertsBefore) if (!used[ak]) closed = true;
      // A list the press opened under its button ('(collapsed)' now '(expanded)'): focus on its first item.
      var opened = heldNode && heldWasCollapsed && heldNode.parentNode === list && /\(expanded\)$/.test(heldNode.textContent);
      var from = dialog && justPressed ? dialog : opened ? heldNode : null;
      if (from) {
        if (heldNode && heldNode.parentNode === list) opener = heldNode.getAttribute('data-key');
        for (var nx = from.nextSibling; nx; nx = nx.nextSibling) {
          var fc = ctrlOf(nx);
          if (fc && /^(BUTTON|A|INPUT|SELECT)$/.test(fc.tagName)) { fc.focus(); return; }
        }
      }
      // ... and when the dialog or the list closes, back on the control that opened it.
      var openerNode = null;
      if (opener) for (var on = 0; on < list.children.length; on++) if (list.children[on].getAttribute('data-key') === opener) { openerNode = list.children[on]; break; }
      if (openerNode && (closed || /\(collapsed\)$/.test(openerNode.textContent)) && (!list.contains(document.activeElement) || document.activeElement === document.body)) {
        opener = null;
        var oc = ctrlOf(openerNode); if (oc && oc.focus) { oc.focus(); return; }
      }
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
    // The control the pilot was on, rebuilt under a new label (the OIS writes a result into it): focus back at its place.
    if (follow && held >= 0 && !list.contains(document.activeElement) && list.children.length) {
      var back = ctrlOf(list.children[Math.min(held, list.children.length - 1)]);
      if (back && back.focus) back.focus();
    }
  };

  document.addEventListener('keydown', function (e) {
    if (e.key === 'F5') { e.preventDefault(); post({ type: 'refresh' }); }
  });
</script>
</body>
</html>";
}

