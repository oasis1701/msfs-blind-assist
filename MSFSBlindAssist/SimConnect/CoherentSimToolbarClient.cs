using System.Diagnostics;
using System.Globalization;
using System.Text;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// MSFS 2024's toolbar panels (Weather, Camera, Communication, Custom Toolbar) for the tablet
    /// window: a row of four panel buttons, the open panel's items under it.
    ///
    /// Choosing a panel opens it in the sim (one toolbar press, only when it reads closed), finds its
    /// <c>Global/Panel.html</c> page by the sim's own name for it and hands that page to a link (a
    /// reader client). Leaving it (another choice, the window hidden, exit) disposes the link and
    /// presses the toolbar button once more only when the panel still reads open; whether it closed is
    /// read off a later list and logged. Never a second press for one close: a press on a closed panel
    /// opens it again, and the pilot cannot see the sim.
    ///
    /// Every state change happens in <see cref="StepAsync"/>, on the loop. Commands, the window's
    /// visibility and the link's pushes set a field and wake the loop (A380C-3); the fields they touch
    /// say who writes them. <see cref="Notice"/> and <see cref="StateUpdated"/> are raised off the UI
    /// thread, and this class never touches a control.
    /// </summary>
    public sealed class CoherentSimToolbarClient : IMcduBridge, IDisposable
    {
        public const string PageName = "Panels";

        /// <summary>The button of <see cref="PanelIds"/>[i] has aidx <c>PanelButtonIdxBase + 1 + i</c>.</summary>
        public const int PanelButtonIdxBase = 980000;

        /// <summary>The four panels, in the toolbar's row order.</summary>
        internal static readonly string[] PanelIds = { "PANEL_WEATHER_REWORKED", "PANEL_CAMERA", "PANEL_ATC", "PANEL_SETTINGS" };

        private const string StateTypeConnected = "fbw_efb_connected";
        private const string StateTypeElements = "fbw_efb_elements";

        private readonly ISimToolbar _toolbar;
        private readonly Func<int, ISimPanelLink> _openLink;
        private readonly SimToolbarTimings _timings;
        private readonly Func<int, CancellationToken, Task> _delay;
        private readonly Func<long> _nowMs;
        private readonly CancellationTokenSource _shutdown = new();
        private readonly SemaphoreSlim _wake = new(0, 1);

        // ---- Fields other threads touch -------------------------------------------------------

        // The panel the pilot chose. Written by EnqueueCommand (a row press, UI thread) and by the
        // step (forgotten); the step forgets it only while it still holds the ID it gave up on.
        private string? _wantedId;

        // The window is visible. Written by SetActive (UI thread) and Dispose; read by the step.
        private volatile bool _active;

        // get_display_elements asked for a push. Set by EnqueueCommand, cleared by the step.
        private volatile bool _pushRequested;

        // The shown panel's link, read by EnqueueCommand to forward a panel command at once.
        // Written by the step only (and by Dispose once the loop has ended).
        private volatile ISimPanelLink? _link;

        // The shown link's latest elements push. Written by the link's push handler (the link's
        // thread), only while that link is still the shown one; read by the step.
        private volatile LinkPush? _linkPush;

        // The last ListAsync answered. Written by the step; read by the window.
        private volatile bool _listAnswered;

        // ---- Step-only state ------------------------------------------------------------------

        private string? _shownId;
        // A panel this client toggled open (the toggle answered true) and has neither shown nor handed
        // to the leave routine yet. Left over at the start of a step, the step that set it failed.
        private string? _openingId;
        // Panels whose opening toggle this client sent and that no list has read open since: a leave
        // that reads one closed must not take it for closed (the state may not have turned yet).
        // The value is when its opening toggle answered (the clock's milliseconds).
        private readonly Dictionary<string, long> _awaitingFirstOpen = new();
        private int? _heldPageId;
        private int _stepsWithoutPush;
        private int _listFailures;
        private bool _gone;
        private bool _connectedSent;
        private bool _contentPushed;
        private string _lastPushSignature = "";
        private IReadOnlyList<SimPanelInfo> _lastList = Array.Empty<SimPanelInfo>();
        private readonly Dictionary<string, string> _names = new();
        private readonly List<CloseCheck> _closeChecks = new();
        private readonly HashSet<string> _loggedFailures = new();

        private Task? _loopTask;
        // Written by Dispose (UI thread); read by the step, which then leaves the panels to Dispose.
        private volatile bool _disposed;

        private sealed record LinkPush(ISimPanelLink Link, Dictionary<string, string> Data);

        /// <summary>
        /// A pending check on a panel this client is closing. <c>AwaitOpen</c>: its opening toggle was
        /// sent but it has read closed since, so the one closing toggle waits until it reads open.
        /// Otherwise the closing toggle was sent and a later list confirms it closed.
        /// </summary>
        private sealed record CloseCheck(string Id, long DeadlineMs, bool AwaitOpen = false);

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;

        /// <summary>A sentence to speak; raised off the UI thread.</summary>
        public event Action<string>? Notice;

        /// <summary>The last list of the toolbar's panels answered.</summary>
        public bool IsBridgeConnected => _listAnswered;

        /// <summary>The panel whose page a link holds.</summary>
        internal string? ShownPanelId => _shownId;

        public CoherentSimToolbarClient()
            : this(new CoherentSimToolbar(), id => CoherentPmdgEfbClient.ForSimPanel(id), new SimToolbarTimings())
        {
        }

        internal CoherentSimToolbarClient(ISimToolbar toolbar, Func<int, ISimPanelLink> openLink, SimToolbarTimings timings,
            Func<int, CancellationToken, Task>? delay = null, Func<long>? nowMs = null)
        {
            _toolbar = toolbar;
            _openLink = openLink;
            _timings = timings;
            _delay = delay ?? ((ms, ct) => Task.Delay(ms, ct));
            _nowMs = nowMs ?? (() => Environment.TickCount64);
        }

        // ---- The window's surface ---------------------------------------------------------------

        /// <summary>Runs <see cref="StepAsync"/>, then waits ListIntervalMs or a wake-up, until Dispose.</summary>
        public void Start()
        {
            if (_loopTask != null || _disposed) return;
            _loopTask = Task.Run(RunLoopAsync);
        }

        /// <summary>The window is visible (true) or hidden (false); wakes the loop.</summary>
        public void SetActive(bool active)
        {
            _active = active;
            Wake();
        }

        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null)
        {
            switch (command)
            {
                case "click_display_element":
                    if (RowPanelOf(payload) is string id)
                    {
                        // A press on the panel being opened or shown changes nothing; on another replaces it.
                        Volatile.Write(ref _wantedId, id);
                        Wake();
                        return;
                    }
                    _link?.EnqueueCommand(command, payload);
                    return;
                case "set_element_value":
                    _link?.EnqueueCommand(command, payload);
                    return;
                case "get_display_elements":
                    _pushRequested = true;
                    _link?.EnqueueCommand(command, payload);
                    Wake();
                    return;
            }
        }

        /// <summary>The panel a row button's aidx names, or null for any other element.</summary>
        private static string? RowPanelOf(Dictionary<string, string>? payload)
        {
            if (payload == null || !payload.TryGetValue("index", out var index)) return null;
            if (!int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int aidx)) return null;
            int i = aidx - PanelButtonIdxBase - 1;
            return i >= 0 && i < PanelIds.Length ? PanelIds[i] : null;
        }

        /// <summary>
        /// Closes the shown panel and a panel being opened, waiting at most ExitCloseMs in all; a
        /// panel whose opening toggle was sent but that still reads closed is closed once it reads open.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            _shutdown.Cancel();
            Wake();

            var clock = Stopwatch.StartNew();
            int Remaining() => Math.Max(0, _timings.ExitCloseMs - (int)clock.ElapsedMilliseconds);

            if (_loopTask != null && !WaitQuietly(_loopTask, Remaining()))
            {
                // The step is still busy: the panel cannot be closed without racing it. Free the page.
                Log.Warn("SimToolbar", "Exit: the toolbar loop did not stop in time; the shown panel is left as it is.");
                try { _link?.Dispose(); } catch (Exception ex) { Log.Warn("SimToolbar", $"Exit: link dispose: {ex.Message}"); }
                return;
            }
            if (_shownId == null && _openingId == null && !HasAwaitOpenCheck()) return;

            using var exitCts = new CancellationTokenSource(Math.Max(1, Remaining()));
            var exit = Task.Run(() => ExitAsync(exitCts.Token));
            if (!WaitQuietly(exit, Remaining()))
                Log.Warn("SimToolbar", $"Exit: closing the panels did not finish within {_timings.ExitCloseMs} ms.");
        }

        /// <summary>Dispose's part, bounded by its token: leave the shown and the opening panel, then
        /// list every PollMs until each panel awaiting its first open reads open (one toggle) or time is up.</summary>
        private async Task ExitAsync(CancellationToken ct)
        {
            if (_shownId is string shown) await LeaveAsync(shown, ct);
            if (_openingId is string opening)
            {
                _openingId = null;
                await LeaveAsync(opening, ct);
            }
            while (HasAwaitOpenCheck())
            {
                var list = await _toolbar.ListAsync(_heldPageId, ct);
                if (list != null) Observe(list);
                await SettleCloseChecksAsync(list, ct);
                if (!HasAwaitOpenCheck()) return;
                await _delay(_timings.PollMs, ct);
            }
        }

        private bool HasAwaitOpenCheck() => _closeChecks.Exists(c => c.AwaitOpen);

        private static bool WaitQuietly(Task task, int timeoutMs)
        {
            try { return task.Wait(timeoutMs); }
            catch (AggregateException) { return true; }   // it ended, by failing: logged where it failed
        }

        private void Wake()
        {
            try { if (_wake.CurrentCount == 0) _wake.Release(); }
            catch (SemaphoreFullException) { }
        }

        private async Task RunLoopAsync()
        {
            var ct = _shutdown.Token;
            while (!ct.IsCancellationRequested)
            {
                try { await StepAsync(ct); }
                // Only this class's own shutdown ends the loop (COH-1).
                catch (Exception ex) when (CoherentConnectionHealth.IsShutdown(ex, ct.IsCancellationRequested)) { break; }
                catch (Exception ex) { LogStepFailure(ex); }

                try { await _wake.WaitAsync(_timings.ListIntervalMs, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            }
        }

        private void LogStepFailure(Exception ex)
        {
            if (_loggedFailures.Add(ex.GetType().FullName ?? ex.GetType().Name))
                Log.Warn("SimToolbar", $"Step failed ({ex.GetType().Name}): {ex.Message}");
        }

        // ---- The step ---------------------------------------------------------------------------

        internal async Task StepAsync(CancellationToken ct = default)
        {
            // Once disposed, Dispose owns every panel still to close.
            if (_disposed) return;

            // Before anything else: a panel the last step toggled open and then failed on.
            await LeaveFailedOpeningAsync(ct);

            // 1. Not active: leave the shown panel, forget the wanted one.
            if (!_active)
            {
                await LeaveWhileHiddenAsync(ct);
                return;
            }

            // The panel chosen again while its close waits for it to read open: the opening takes over.
            TakeOverAwaitOpenCheck();

            // 2. The toolbar's list.
            var list = await ReadListAsync(ct);
            if (list == null) return;

            // 3. The shown panel closed in the sim.
            DropShownIfClosed(list);

            // 4. A wanted panel that is not the shown one.
            await OpenWantedAsync(list, ct);
            if (_disposed) return;

            // 5. A shown panel whose reader never filled, keeps being refused, or reads another page.
            var push = CurrentPush();
            await DropBrokenLinkAsync(push, ct);

            // 6. The merged payload.
            PushPayload(CurrentPush());
        }

        /// <summary>
        /// A step failed or was cancelled while opening a panel it had toggled: leave it now. Still the
        /// pilot's choice, it counts as not opened (as running out does), so it is not opened again.
        /// </summary>
        private async Task LeaveFailedOpeningAsync(CancellationToken ct)
        {
            if (_openingId is not string failed) return;
            _openingId = null;
            Log.Info("SimToolbar", $"Leaving {failed}: the step opening it failed");
            if (Volatile.Read(ref _wantedId) == failed) await CouldNotOpenAsync(failed, ct);
            else await LeaveAsync(failed, ct);
        }

        /// <summary>Point 5 of the ruling: a pending "close when it reads open" on the wanted panel is
        /// dropped. It stays awaiting its first open (one this client toggled), so the opening sends no
        /// second toggle while it still reads closed.</summary>
        private void TakeOverAwaitOpenCheck()
        {
            string? wanted = Volatile.Read(ref _wantedId);
            if (wanted == null) return;
            if (_closeChecks.RemoveAll(c => c.AwaitOpen && c.Id == wanted) > 0)
                Log.Info("SimToolbar", $"{wanted} chosen again: its pending close is dropped");
        }

        /// <summary>Step 1. Lists only to leave a panel or to settle a pending close check.</summary>
        private async Task LeaveWhileHiddenAsync(CancellationToken ct)
        {
            Volatile.Write(ref _wantedId, null);
            if (_shownId is string shown)
            {
                await LeaveAsync(shown, ct);
                return;
            }
            if (_closeChecks.Count == 0) return;
            var list = await _toolbar.ListAsync(_heldPageId, ct);
            if (list != null) Observe(list);
            await SettleCloseChecksAsync(list, ct);
        }

        /// <summary>Step 2. Null when the toolbar was not reached; the third such in a row drops the link.</summary>
        private async Task<IReadOnlyList<SimPanelInfo>?> ReadListAsync(CancellationToken ct)
        {
            var list = await _toolbar.ListAsync(_heldPageId, ct);
            if (list != null) Observe(list);
            await SettleCloseChecksAsync(list, ct);
            if (list == null)
            {
                _listAnswered = false;
                _listFailures++;
                if (_listFailures >= _timings.ListFailuresBeforeGone && !_gone) ToolbarGone();
                return null;
            }

            _listFailures = 0;
            _gone = false;
            _listAnswered = true;
            _lastList = list;
            if (!_connectedSent)
            {
                _connectedSent = true;
                Raise(StateTypeConnected, new Dictionary<string, string>());
            }
            return list;
        }

        private void ToolbarGone()
        {
            _gone = true;
            string? shown = _shownId;
            DropLink();
            if (shown != null)
            {
                ForgetWanted(shown);
                RaiseNotice($"{NameOf(shown)} panel closed.");
            }
            if (_contentPushed)
                PushLines(withRow: false, "Waiting for the simulator's toolbar.");
        }

        /// <summary>Step 3.</summary>
        private void DropShownIfClosed(IReadOnlyList<SimPanelInfo> list)
        {
            if (_shownId is not string shown) return;
            var info = Find(list, shown);
            if (info != null && info.IsOpen) return;
            // Its page was found, but the toolbar's state may not have turned yet: not closed until
            // CloseCheckMs after the opening toggle.
            if (info != null && _awaitingFirstOpen.TryGetValue(shown, out long toggledMs)
                && _nowMs() < toggledMs + _timings.CloseCheckMs) return;
            DropLink();
            ForgetWanted(shown);
            RaiseNotice($"{NameOf(shown)} panel closed.");
        }

        /// <summary>Step 4: leave the shown panel, then open the wanted one.</summary>
        private async Task OpenWantedAsync(IReadOnlyList<SimPanelInfo> list, CancellationToken ct)
        {
            string? wanted = Volatile.Read(ref _wantedId);
            if (wanted == null || wanted == _shownId) return;
            if (_shownId is string shown) await LeaveAsync(shown, ct);

            var info = Find(list, wanted);
            if (info == null)
            {
                // Its button left the toolbar since the row was shown.
                RaiseNotice($"Could not open the {NameOf(wanted)} panel.");
                ForgetWanted(wanted);
                return;
            }
            if (!info.IsOpen)
            {
                if (_awaitingFirstOpen.ContainsKey(wanted))
                    _openingId = wanted;            // toggled already (point 5): its state has not turned yet
                else if (await _toolbar.ToggleAsync(wanted, _heldPageId, ct))
                {
                    // Ours to close from this moment, link or no link.
                    _openingId = wanted;
                    _awaitingFirstOpen[wanted] = _nowMs();
                }
            }

            for (int attempt = 1; ; attempt++)
            {
                if (_disposed) return;              // Dispose leaves _openingId itself
                if (Volatile.Read(ref _wantedId) != wanted || !_active)
                {
                    _openingId = null;
                    await LeaveAsync(wanted, ct);   // given up: the choice changed or the window hid
                    return;
                }
                if (await _toolbar.FindPanelPageAsync(info.Name, ct) is int pageId)
                {
                    if (_disposed) return;
                    ShowPanel(wanted, pageId);
                    return;
                }
                if (attempt >= _timings.OpenAttempts)
                {
                    _openingId = null;
                    await CouldNotOpenAsync(wanted, ct);
                    return;
                }
                await _delay(_timings.PollMs, ct);
            }
        }

        private void ShowPanel(string id, int pageId)
        {
            _openingId = null;
            // Held from this moment, before the link's first connection, so no toolbar call probes the page.
            _heldPageId = pageId;
            var link = _openLink(pageId);
            link.StateUpdated += (_, e) => OnLinkPush(link, e);
            _shownId = id;
            _stepsWithoutPush = 0;
            _link = link;
            link.Start();
            link.SetActive(true);
            Log.Info("SimToolbar", $"Showing {id} on page {pageId}");
        }

        private void OnLinkPush(ISimPanelLink link, EFBStateUpdateEventArgs e)
        {
            if (e.Type != StateTypeElements || !ReferenceEquals(link, _link)) return;
            _linkPush = new LinkPush(link, e.Data);
            Wake();
        }

        private LinkPush? CurrentPush()
        {
            var push = _linkPush;
            return push != null && ReferenceEquals(push.Link, _link) ? push : null;
        }

        /// <summary>Step 5.</summary>
        private async Task DropBrokenLinkAsync(LinkPush? push, CancellationToken ct)
        {
            if (_shownId is not string shown || _link is not ISimPanelLink link) return;
            string? why = null;
            if (push == null && ++_stepsWithoutPush >= _timings.FirstPushSteps) why = "no push";
            else if (link.SimKeepsRefusing) why = "the sim keeps refusing the page";
            else if (push != null && push.Data.TryGetValue("page", out var page) && page.Length > 0 && page != shown)
                why = $"the reader is on {page}";
            if (why == null) return;
            Log.Info("SimToolbar", $"Dropping {shown}: {why}");
            await CouldNotOpenAsync(shown, ct);
        }

        /// <summary>Running out (step 4) or a broken link (step 5): close again, say so, forget the choice.</summary>
        private async Task CouldNotOpenAsync(string id, CancellationToken ct)
        {
            await LeaveAsync(id, ct);
            RaiseNotice($"Could not open the {NameOf(id)} panel.");
            ForgetWanted(id);
        }

        /// <summary>
        /// Leave and "close again" in one: dispose the link first, read the list, and send ONE toggle
        /// only if the panel reads open. Whether it closed is settled by a later list. A panel whose
        /// opening toggle this client sent and that has not read open since is not taken for closed
        /// when it reads closed: its one closing toggle waits until it reads open (an AwaitOpen check).
        /// </summary>
        private async Task LeaveAsync(string id, CancellationToken ct)
        {
            // The page the link held stays named for this list and toggle: its socket is just going.
            int? held = _heldPageId;
            DropLink();
            // This leave decides for the panel itself, so an earlier AwaitOpen check on it cannot add a toggle.
            var prior = _closeChecks.Find(c => c.AwaitOpen && c.Id == id);
            if (prior != null) _closeChecks.Remove(prior);
            var list = await _toolbar.ListAsync(held, ct);
            if (list != null) Observe(list);
            await SettleCloseChecksAsync(list, ct);
            var info = list == null ? null : Find(list, id);
            if (info != null && info.IsOpen)
            {
                await SendCloseAsync(id, held, ct);
                return;
            }
            if (_awaitingFirstOpen.ContainsKey(id))
            {
                _closeChecks.Add(new CloseCheck(id, prior?.DeadlineMs ?? _nowMs() + _timings.CloseCheckMs, AwaitOpen: true));
                Log.Info("SimToolbar", $"Leaving {id}: it reads {(list == null ? "unknown" : "closed")} since its opening press; closing once it reads open");
                return;
            }
            if (list == null) Log.Warn("SimToolbar", $"Leaving {id}: the toolbar was not read; no press sent.");
        }

        /// <summary>The ONE closing toggle, then a check that a later list reads it closed.</summary>
        private async Task SendCloseAsync(string id, int? held, CancellationToken ct)
        {
            bool sent = await _toolbar.ToggleAsync(id, held, ct);
            if (!sent) Log.Warn("SimToolbar", $"Closing {id}: the toolbar press was not sent.");
            _closeChecks.Add(new CloseCheck(id, _nowMs() + _timings.CloseCheckMs));
        }

        private void DropLink()
        {
            var link = _link;
            _link = null;
            _linkPush = null;
            _shownId = null;
            _heldPageId = null;
            _stepsWithoutPush = 0;
            if (link == null) return;
            try { link.Dispose(); }
            catch (Exception ex) { Log.Warn("SimToolbar", $"Link dispose: {ex.Message}"); }
        }

        /// <summary>
        /// Settles the pending checks against a list (null: not read). A close check: logged once it
        /// reads closed, or at its deadline. An AwaitOpen check: once it reads open, the ONE closing
        /// toggle and a close check in its place; at its deadline, never opened, cleared untoggled.
        /// </summary>
        private async Task SettleCloseChecksAsync(IReadOnlyList<SimPanelInfo>? list, CancellationToken ct)
        {
            if (_closeChecks.Count == 0) return;
            long now = _nowMs();
            foreach (var check in _closeChecks.ToList())
            {
                var info = list == null ? null : Find(list, check.Id);
                if (check.AwaitOpen)
                {
                    if (info != null && info.IsOpen)
                    {
                        _closeChecks.Remove(check);
                        await SendCloseAsync(check.Id, _heldPageId, ct);
                    }
                    else if (now >= check.DeadlineMs)
                    {
                        _closeChecks.Remove(check);
                        _awaitingFirstOpen.Remove(check.Id);
                        Log.Info("SimToolbar", $"{check.Id} never opened");
                    }
                    continue;
                }
                if (info != null && !info.IsOpen)
                    Log.Info("SimToolbar", $"Closed {check.Id}: state {info.State}");
                else if (now >= check.DeadlineMs)
                    Log.Warn("SimToolbar", info != null
                        ? $"{check.Id} still open after its close: state {info.State}"
                        : $"Close of {check.Id} not confirmed: the toolbar did not list it");
                else continue;
                _closeChecks.Remove(check);
            }
        }

        private void ForgetWanted(string id) => Interlocked.CompareExchange(ref _wantedId, null, id);

        /// <summary>Every list read: the names it gives, and which toggled panels now read open.</summary>
        private void Observe(IReadOnlyList<SimPanelInfo> list)
        {
            foreach (var panel in list)
            {
                _names[panel.Id] = panel.Name;
                if (panel.IsOpen) _awaitingFirstOpen.Remove(panel.Id);
            }
        }

        private string NameOf(string id) => _names.TryGetValue(id, out var name) ? name : id;

        private static SimPanelInfo? Find(IReadOnlyList<SimPanelInfo> list, string id)
        {
            foreach (var panel in list) if (panel.Id == id) return panel;
            return null;
        }

        // ---- The payload ------------------------------------------------------------------------

        /// <summary>Step 6: the row, then one line or the link's items; pushed when changed or asked for.</summary>
        private void PushPayload(LinkPush? push)
        {
            string? wanted = Volatile.Read(ref _wantedId);
            if (_shownId != null && push != null)
            {
                var data = RowPayload(out int rows);
                int linkCount = push.Data.TryGetValue("count", out var c)
                    && int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
                // Copied, never rebuilt: every field the reader pushed, its value string untouched.
                foreach (var kv in push.Data)
                    if (ShiftItemKey(kv.Key, rows) is string key) data[key] = kv.Value;
                data["count"] = (rows + linkCount).ToString(CultureInfo.InvariantCulture);
                Send(data);
            }
            else if ((_shownId ?? wanted) is string opening)
                PushLines(withRow: true, $"Opening {NameOf(opening)}…");
            else
                PushLines(withRow: true, "Choose a panel.");
        }

        private static string? ShiftItemKey(string key, int rows)
        {
            if (!key.StartsWith("items.", StringComparison.Ordinal)) return null;
            int dot = key.IndexOf('.', 6);
            if (dot < 0) return null;
            if (!int.TryParse(key.AsSpan(6, dot - 6), NumberStyles.None, CultureInfo.InvariantCulture, out int i)) return null;
            return "items." + (i + rows).ToString(CultureInfo.InvariantCulture) + key.Substring(dot);
        }

        private void PushLines(bool withRow, string line)
        {
            Dictionary<string, string> data;
            int rows = 0;
            if (withRow) data = RowPayload(out rows);
            else data = new Dictionary<string, string> { ["page"] = PageName };
            string p = "items." + rows.ToString(CultureInfo.InvariantCulture) + ".";
            data[p + "aidx"] = "0";
            data[p + "text"] = line;
            data[p + "kind"] = "static";
            data[p + "clickable"] = "false";
            data["count"] = (rows + 1).ToString(CultureInfo.InvariantCulture);
            Send(data);
        }

        /// <summary>One tab per listed panel, in <see cref="PanelIds"/> order, with its reserved aidx.</summary>
        private Dictionary<string, string> RowPayload(out int rows)
        {
            var data = new Dictionary<string, string> { ["page"] = PageName };
            rows = 0;
            for (int i = 0; i < PanelIds.Length; i++)
            {
                var info = Find(_lastList, PanelIds[i]);
                if (info == null) continue;
                string suffix = info.Id == _shownId ? " (current page)" : info.IsOpen ? " (open)" : "";
                string p = "items." + rows.ToString(CultureInfo.InvariantCulture) + ".";
                data[p + "aidx"] = (PanelButtonIdxBase + 1 + i).ToString(CultureInfo.InvariantCulture);
                data[p + "text"] = info.Name + suffix;
                data[p + "kind"] = "tab";
                data[p + "clickable"] = "true";
                data[p + "key"] = "panel:" + info.Id;
                rows++;
            }
            return data;
        }

        private void Send(Dictionary<string, string> data)
        {
            string signature = Signature(data);
            bool asked = _pushRequested;
            _pushRequested = false;
            if (!asked && signature == _lastPushSignature) return;
            _lastPushSignature = signature;
            _contentPushed = true;
            Raise(StateTypeElements, data);
        }

        private static string Signature(Dictionary<string, string> data)
        {
            var sb = new StringBuilder();
            foreach (var kv in data.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                sb.Append(kv.Key).Append('\u001f').Append(kv.Value).Append('\u001e');
            return sb.ToString();
        }

        // ---- Raising ------------------------------------------------------------------------------

        private void Raise(string type, Dictionary<string, string> data)
        {
            try { StateUpdated?.Invoke(this, new EFBStateUpdateEventArgs { Type = type, Data = data }); }
            catch (Exception ex) { Log.Warn("SimToolbar", $"StateUpdated handler: {ex.Message}"); }
        }

        private void RaiseNotice(string text)
        {
            try { Notice?.Invoke(text); }
            catch (Exception ex) { Log.Warn("SimToolbar", $"Notice handler: {ex.Message}"); }
        }
    }
}
