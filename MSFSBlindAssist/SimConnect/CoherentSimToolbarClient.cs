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
    /// presses the toolbar button once more only when the panel reads open.
    ///
    /// A panel this client must still close is held in ONE owner list (<see cref="_owned"/>) from the
    /// moment it is left until a list that ANSWERED settles it: never dropped on a deadline alone, an
    /// exception, a cancellation or the start of <see cref="Dispose"/>. <c>CloseWhenOpen</c> sends the
    /// one closing toggle on the next open reading; <c>Closing</c> (that toggle answered true) waits
    /// for a closed reading, and is never toggled again. A press on a closed panel opens it again,
    /// and the pilot cannot see the sim.
    ///
    /// Every state change happens in <see cref="StepAsync"/>, on the loop, or in the exit routine
    /// once the loop has ended. Commands, the window's visibility and the link's pushes set a field
    /// and wake the loop (A380C-3); the fields they touch say who writes them. <see cref="Notice"/>
    /// and <see cref="StateUpdated"/> are raised off the UI thread, and this class never touches a control.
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
        // The loop's token. Canceled by Dispose only after the running step had its share of the exit time.
        private readonly CancellationTokenSource _shutdown = new();

        // ---- Fields other threads touch -------------------------------------------------------

        // The panel the pilot chose. Written by EnqueueCommand (a row press, UI thread) and by the
        // step (forgotten); the step forgets it only while it still holds the ID it gave up on.
        private string? _wantedId;

        // The window is visible. Written by SetActive (UI thread) and Dispose; read by the step.
        private volatile bool _active;

        // The window was hidden since the pilot's last row press: a failed opening is then not
        // announced (hiding is the pilot's own act). Written by SetActive and EnqueueCommand (UI thread).
        private volatile bool _hiddenSinceChoice;

        // get_display_elements asked for a push (1). Set by EnqueueCommand, taken by the step's send.
        private int _pushRequested;

        // The shown panel's link, read by EnqueueCommand to forward a panel command at once.
        // Written by the step (and by the exit routine once the loop has ended).
        private volatile ISimPanelLink? _link;

        // The shown link's latest elements push. Written by the link's push handler (the link's
        // thread), only while that link is still the shown one; read by the step.
        private volatile LinkPush? _linkPush;

        // The last ListAsync answered. Written by the step; read by the window.
        private volatile bool _listAnswered;

        // Dispose began. Written by Dispose (UI thread); from then on the step stops at its next
        // check, sends no opening toggle, raises nothing, and leaves every panel to the exit routine.
        private volatile bool _disposed;

        // Completed to wake the loop's wait. Completed by Wake (any thread); replaced by the loop.
        private volatile TaskCompletionSource _wake = NewWake();

        // ---- Step-only state (the exit routine's once the loop has ended) -----------------------

        // _wantedId read once at the start of the step; updated by the step when it forgets the
        // choice or sees a new one mid-opening.
        private string? _stepWanted;
        private string? _shownId;
        // A panel this client toggled open (the toggle answered true) and has neither shown nor handed
        // to the leave routine yet. Left over at the start of a step, the step that set it failed.
        private string? _openingId;
        // Panels whose opening toggle this client sent and that no list has read open since, with the
        // clock's milliseconds of that toggle.
        private readonly Dictionary<string, long> _awaitingFirstOpen = new();
        // The owner list: every panel this client must still close, by ID.
        private readonly Dictionary<string, OwnedPanel> _owned = new();
        private int? _heldPageId;
        private int _stepsWithoutPush;
        private int _listFailures;
        private bool _gone;
        private bool _connectedSent;
        private bool _contentPushed;
        private string _lastPushSignature = "";
        private IReadOnlyList<SimPanelInfo> _lastList = Array.Empty<SimPanelInfo>();
        private readonly Dictionary<string, string> _names = new();
        private readonly HashSet<string> _loggedFailures = new();

        private Task? _loopTask;

        private sealed record LinkPush(ISimPanelLink Link, Dictionary<string, string> Data);

        private enum CloseState
        {
            /// <summary>Send the closing toggle on the next open reading.</summary>
            CloseWhenOpen,
            /// <summary>The closing toggle answered true: verify on a later list; never toggled again.</summary>
            Closing,
        }

        /// <summary>
        /// A panel this client must still close. <c>AwaitingOpen</c>: left while its opening toggle had
        /// not read open yet, so a closed reading before <c>DeadlineMs</c> does not settle it (the
        /// opening may still land). <c>DeadlineMs</c> also ends an inactive client's polling for it.
        /// </summary>
        private sealed class OwnedPanel
        {
            public required string Id;
            public CloseState State;
            public bool AwaitingOpen;
            public long DeadlineMs;
        }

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
            if (_disposed) return;
            if (!active) _hiddenSinceChoice = true;
            _active = active;
            Wake();
        }

        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null)
        {
            if (_disposed) return;
            switch (command)
            {
                case "click_display_element":
                    if (RowPanelOf(payload) is string id)
                    {
                        // A press on the panel being opened or shown changes nothing; on another replaces it.
                        _hiddenSinceChoice = false;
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
                    Interlocked.Exchange(ref _pushRequested, 1);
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

        // ---- Exit -------------------------------------------------------------------------------

        /// <summary>
        /// Closes every panel this client owns, returning within ExitCloseMs in every case. The running
        /// step gets half of that time to end by itself (a leave in flight finishes), is canceled only
        /// then, and the exit routine spends what is left closing the shown panel, a panel being opened
        /// and every owner-list entry on an open reading.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            Wake();

            var clock = Stopwatch.StartNew();
            int Remaining() => Math.Max(0, _timings.ExitCloseMs - (int)clock.ElapsedMilliseconds);

            if (_loopTask is Task loop && !WaitQuietly(loop, _timings.ExitCloseMs / 2))
            {
                _shutdown.Cancel();
                if (!WaitQuietly(loop, Remaining()))
                {
                    // The step is still busy: the panels cannot be closed without racing it. Free the page.
                    Log.Warn("SimToolbar", "Exit: the toolbar loop did not stop in time; its panels are left as they are.");
                    try { _link?.Dispose(); } catch (Exception ex) { Log.Warn("SimToolbar", $"Exit: link dispose: {ex.Message}"); }
                    return;
                }
            }
            _shutdown.Cancel();
            if (_shownId == null && _openingId == null && !HasEntry(CloseState.CloseWhenOpen)) return;

            // The exit routine's own token: it stays alive until the routine has ended.
            var exitCts = new CancellationTokenSource(Math.Max(1, Remaining()));
            var exit = Task.Run(() => ExitAsync(exitCts.Token));
            _ = exit.ContinueWith(_ => exitCts.Dispose(), TaskScheduler.Default);
            if (!WaitQuietly(exit, Remaining()))
                Log.Warn("SimToolbar", $"Exit: closing the panels did not finish within {_timings.ExitCloseMs} ms.");
        }

        /// <summary>
        /// Every panel this client owns gets its closing toggle on an open reading: the list is read
        /// every PollMs while one is unsettled; one toggle per panel that reads open, none for one that
        /// reads closed. When the token's time is up nothing more is sent.
        /// </summary>
        private async Task ExitAsync(CancellationToken ct)
        {
            if (_shownId is string shown)
            {
                DropLink();
                Own(shown);
            }
            if (_openingId is string opening)
            {
                _openingId = null;
                Own(opening);
            }
            while (!ct.IsCancellationRequested && HasEntry(CloseState.CloseWhenOpen))
            {
                var list = await _toolbar.ListAsync(null, ct);
                if (ct.IsCancellationRequested) return;
                if (list != null)
                {
                    Observe(list);
                    await SettleOwnedAsync(list, null, ct);
                    if (!HasEntry(CloseState.CloseWhenOpen)) return;
                }
                await _delay(_timings.PollMs, ct);
            }
        }

        private static bool WaitQuietly(Task task, int timeoutMs)
        {
            try { return task.Wait(timeoutMs); }
            catch (AggregateException) { return true; }   // it ended, by failing: logged where it failed
        }

        // ---- The loop ---------------------------------------------------------------------------

        private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        private void Wake() => _wake.TrySetResult();

        private async Task RunLoopAsync()
        {
            var ct = _shutdown.Token;
            while (!_disposed)
            {
                // A wake before this step is served by it: a new one completes the next wait.
                if (_wake.Task.IsCompleted) _wake = NewWake();
                try { await StepAsync(ct); }
                // Only this class's own shutdown ends the loop (COH-1).
                catch (Exception ex) when (CoherentConnectionHealth.IsShutdown(ex, ct.IsCancellationRequested)) { break; }
                catch (Exception ex) { LogStepFailure(ex); }
                if (_disposed) break;

                Task wait;
                try { wait = _delay(_timings.ListIntervalMs, ct); }
                catch (OperationCanceledException) { break; }
                await Task.WhenAny(wait, _wake.Task);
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
            // Once Dispose began, the exit routine owns every panel still to close.
            if (_disposed) return;
            _stepWanted = Volatile.Read(ref _wantedId);

            // Before anything else: a panel the last step toggled open and then failed on.
            await LeaveFailedOpeningAsync(ct);

            // 1. Not active: leave the shown panel, forget the wanted one.
            if (!_active)
            {
                await LeaveWhileHiddenAsync(ct);
                return;
            }

            // The panel chosen again while its close waits for an open reading: the opening takes over.
            TakeOverCloseWhenOpen();

            // 2. The toolbar's list.
            var list = await ReadListAsync(ct);
            if (list == null || _disposed) return;

            // 3. The shown panel closed in the sim.
            DropShownIfClosed(list);

            // 4. A wanted panel that is not the shown one.
            await OpenWantedAsync(list, ct);
            if (_disposed) return;

            // 5. A shown panel whose reader never filled, keeps being refused, or reads another page.
            await DropBrokenLinkAsync(CurrentPush(), ct);
            if (_disposed) return;

            // 6. The merged payload.
            PushPayload(CurrentPush());
        }

        /// <summary>
        /// A step failed or was canceled while opening a panel it had toggled: leave it now. Still the
        /// pilot's choice, it counts as not opened (as running out does), so it is not opened again.
        /// </summary>
        private async Task LeaveFailedOpeningAsync(CancellationToken ct)
        {
            if (_openingId is not string failed) return;
            _openingId = null;
            Log.Info("SimToolbar", $"Leaving {failed}: the step opening it failed");
            if (_stepWanted == failed) await CouldNotOpenAsync(failed, ct);
            else await LeaveAsync(failed, ct);
        }

        /// <summary>A <c>CloseWhenOpen</c> entry on the wanted panel is dropped: the opening takes over.</summary>
        private void TakeOverCloseWhenOpen()
        {
            if (_stepWanted is not string wanted) return;
            if (_owned.TryGetValue(wanted, out var entry) && entry.State == CloseState.CloseWhenOpen)
            {
                _owned.Remove(wanted);
                Log.Info("SimToolbar", $"{wanted} chosen again: its pending close is dropped");
            }
        }

        /// <summary>
        /// Step 1. Lists only to leave a panel, or for an owner-list entry still inside its deadline;
        /// past every deadline an entry stays without polling, for the next list that answers.
        /// </summary>
        private async Task LeaveWhileHiddenAsync(CancellationToken ct)
        {
            Volatile.Write(ref _wantedId, null);
            _stepWanted = null;
            if (_shownId is string shown)
            {
                await LeaveAsync(shown, ct);
                return;
            }
            long now = _nowMs();
            bool polling = false;
            foreach (var entry in _owned.Values) if (now < entry.DeadlineMs) { polling = true; break; }
            if (!polling) return;
            var list = await _toolbar.ListAsync(_heldPageId, ct);
            if (list == null) return;
            Observe(list);
            await SettleOwnedAsync(list, _heldPageId, ct);
        }

        /// <summary>Step 2. Null when the toolbar was not reached; the third such in a row: <see cref="ToolbarGone"/>.</summary>
        private async Task<IReadOnlyList<SimPanelInfo>?> ReadListAsync(CancellationToken ct)
        {
            var list = await _toolbar.ListAsync(_heldPageId, ct);
            if (list == null)
            {
                // A list that failed because exit began says nothing about the toolbar.
                if (_disposed) return null;
                _listAnswered = false;
                _listFailures++;
                if (_listFailures >= _timings.ListFailuresBeforeGone && !_gone) ToolbarGone();
                return null;
            }

            _listFailures = 0;
            _gone = false;
            _listAnswered = true;
            _lastList = list;
            Observe(list);
            await SettleOwnedAsync(list, _heldPageId, ct);
            if (!_connectedSent)
            {
                _connectedSent = true;
                Raise(StateTypeConnected, new Dictionary<string, string>());
            }
            return list;
        }

        /// <summary>
        /// The toolbar went away: a shown panel's link is dropped, the pilot told it closed, and it is
        /// owned until a list reads it; a panel chosen but not shown yet is forgotten. Nothing opens by
        /// itself when the toolbar answers again.
        /// </summary>
        private void ToolbarGone()
        {
            _gone = true;
            if (_shownId is string shown)
            {
                DropLink();
                Own(shown);
                ForgetWanted(shown);
                RaiseNotice($"{NameOf(shown)} panel closed.");
            }
            if (_stepWanted is string wanted)
            {
                ForgetWanted(wanted);
                if (!_hiddenSinceChoice) RaiseNotice($"Could not open the {NameOf(wanted)} panel.");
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
            if (info != null && ToggledOpenRecently(shown)) return;
            DropLink();
            ForgetWanted(shown);
            RaiseNotice($"{NameOf(shown)} panel closed.");
        }

        /// <summary>Step 4: leave the shown panel, then open the wanted one.</summary>
        private async Task OpenWantedAsync(IReadOnlyList<SimPanelInfo> list, CancellationToken ct)
        {
            string? wanted = _stepWanted;
            if (wanted == null || wanted == _shownId) return;
            if (_shownId is string shown) await LeaveAsync(shown, ct);
            if (_disposed) return;

            // Still closing from an earlier leave: neither toggled nor shown until that settles.
            if (_owned.TryGetValue(wanted, out var entry) && entry.State == CloseState.Closing) return;

            var info = Find(list, wanted);
            if (info == null)
            {
                // Its button left the toolbar since the row was shown.
                if (!_hiddenSinceChoice) RaiseNotice($"Could not open the {NameOf(wanted)} panel.");
                ForgetWanted(wanted);
                return;
            }
            if (!info.IsOpen)
            {
                if (ToggledOpenRecently(wanted))
                    _openingId = wanted;            // toggled already: its state has not turned yet
                else if (await _toolbar.ToggleAsync(wanted, _heldPageId, ct))
                {
                    // Ours to close from this moment, link or no link.
                    _openingId = wanted;
                    _awaitingFirstOpen[wanted] = _nowMs();
                }
            }

            for (int attempt = 1; ; attempt++)
            {
                if (_disposed) return;              // the exit routine leaves _openingId itself
                string? current = Volatile.Read(ref _wantedId);
                if (current != wanted || !_active)
                {
                    // Given up: the choice changed or the window hid.
                    _stepWanted = _active ? current : null;
                    _openingId = null;
                    await LeaveAsync(wanted, ct);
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

        /// <summary>Toggled open by this client within CloseCheckMs, and not read open since.</summary>
        private bool ToggledOpenRecently(string id) =>
            _awaitingFirstOpen.TryGetValue(id, out long toggledMs) && _nowMs() < toggledMs + _timings.CloseCheckMs;

        private void ShowPanel(string id, int pageId)
        {
            // Held from this moment, before the link's first connection, so no toolbar call probes the page.
            _heldPageId = pageId;
            var link = _openLink(pageId);
            link.StateUpdated += (_, e) => OnLinkPush(link, e);
            _shownId = id;
            _stepsWithoutPush = 0;
            _link = link;
            _openingId = null;                      // the link exists: it is the shown panel now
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
            if (!_hiddenSinceChoice) RaiseNotice($"Could not open the {NameOf(id)} panel.");
            ForgetWanted(id);
        }

        // ---- Leaving and the owner list -----------------------------------------------------------

        /// <summary>
        /// Leave and "close again" in one: the panel goes into the owner list BEFORE the first await,
        /// the link is disposed, the list is read, and the settle sends ONE toggle only if it reads
        /// open. A list that does not answer, or a leave that ends early, leaves the entry to a later list.
        /// </summary>
        private async Task LeaveAsync(string id, CancellationToken ct)
        {
            // The page the link held stays named for this list and toggle: its socket is just going.
            int? held = _heldPageId;
            if (_shownId == id) DropLink();
            if (!Own(id)) return;                   // still closing from an earlier leave: no second toggle
            var list = await _toolbar.ListAsync(held, ct);
            if (list == null)
            {
                Log.Warn("SimToolbar", $"Leaving {id}: the toolbar was not read; closing it on the next open reading.");
                return;
            }
            Observe(list);
            await SettleOwnedAsync(list, held, ct);
        }

        /// <summary>
        /// Puts the panel in the owner list as <c>CloseWhenOpen</c> (keeping an entry it already has);
        /// false when it is already <c>Closing</c>, whose toggle must not be sent again.
        /// </summary>
        private bool Own(string id)
        {
            if (_owned.TryGetValue(id, out var entry))
                return entry.State == CloseState.CloseWhenOpen;
            _owned[id] = new OwnedPanel
            {
                Id = id,
                State = CloseState.CloseWhenOpen,
                AwaitingOpen = _awaitingFirstOpen.ContainsKey(id),
                DeadlineMs = _nowMs() + _timings.CloseCheckMs,
            };
            return true;
        }

        /// <summary>
        /// Settles the owner list against a list that answered. <c>CloseWhenOpen</c>: reads open, ONE
        /// toggle (true: it becomes <c>Closing</c>; false: it stays); reads closed, cleared, except one
        /// awaiting its opening, which stays until its deadline. <c>Closing</c>: reads closed, cleared;
        /// still open after its deadline, cleared with "<name> panel did not close.".
        /// </summary>
        private async Task SettleOwnedAsync(IReadOnlyList<SimPanelInfo> list, int? held, CancellationToken ct)
        {
            if (_owned.Count == 0) return;
            foreach (var entry in _owned.Values.ToList())
            {
                var info = Find(list, entry.Id);
                if (info == null) continue;          // not listed: says nothing about its state
                long now = _nowMs();
                if (entry.State == CloseState.CloseWhenOpen)
                {
                    if (info.IsOpen)
                    {
                        if (ct.IsCancellationRequested) continue;   // time is up: nothing more is sent
                        if (await _toolbar.ToggleAsync(entry.Id, held, ct))
                        {
                            entry.State = CloseState.Closing;
                            entry.DeadlineMs = _nowMs() + _timings.CloseCheckMs;
                        }
                        else Log.Warn("SimToolbar", $"Closing {entry.Id}: the toolbar press was not sent; again on the next open reading.");
                    }
                    else if (entry.AwaitingOpen && now < entry.DeadlineMs) { }
                    else
                    {
                        _owned.Remove(entry.Id);
                        if (entry.AwaitingOpen)
                        {
                            _awaitingFirstOpen.Remove(entry.Id);
                            Log.Info("SimToolbar", $"{entry.Id} never opened");
                        }
                        else Log.Info("SimToolbar", $"Closed {entry.Id}: state {info.State}");
                    }
                }
                else if (!info.IsOpen)
                {
                    _owned.Remove(entry.Id);
                    Log.Info("SimToolbar", $"Closed {entry.Id}: state {info.State}");
                }
                else if (now >= entry.DeadlineMs)
                {
                    _owned.Remove(entry.Id);
                    Log.Warn("SimToolbar", $"{entry.Id} still open after its close: state {info.State}");
                    RaiseNotice($"{NameOf(entry.Id)} panel did not close.");
                }
            }
        }

        private bool HasEntry(CloseState state)
        {
            foreach (var entry in _owned.Values) if (entry.State == state) return true;
            return false;
        }

        private bool IsClosing(string id) => _owned.TryGetValue(id, out var entry) && entry.State == CloseState.Closing;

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

        private void ForgetWanted(string id)
        {
            Interlocked.CompareExchange(ref _wantedId, null, id);
            if (_stepWanted == id) _stepWanted = null;
        }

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
            else if ((_shownId ?? _stepWanted) is string opening)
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

        /// <summary>
        /// One tab per listed panel, in <see cref="PanelIds"/> order, with its reserved aidx. A panel
        /// still closing from a leave does not read " (open)".
        /// </summary>
        private Dictionary<string, string> RowPayload(out int rows)
        {
            var data = new Dictionary<string, string> { ["page"] = PageName };
            rows = 0;
            for (int i = 0; i < PanelIds.Length; i++)
            {
                var info = Find(_lastList, PanelIds[i]);
                if (info == null) continue;
                string suffix = info.Id == _shownId ? " (current page)"
                    : info.IsOpen && !IsClosing(info.Id) ? " (open)" : "";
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
            if (_disposed) return;
            string signature = Signature(data);
            bool asked = Interlocked.Exchange(ref _pushRequested, 0) == 1;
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

        // ---- Raising: nothing once Dispose began ----------------------------------------------------

        private void Raise(string type, Dictionary<string, string> data)
        {
            if (_disposed) return;
            try { StateUpdated?.Invoke(this, new EFBStateUpdateEventArgs { Type = type, Data = data }); }
            catch (Exception ex) { Log.Warn("SimToolbar", $"StateUpdated handler: {ex.Message}"); }
        }

        private void RaiseNotice(string text)
        {
            if (_disposed) return;
            try { Notice?.Invoke(text); }
            catch (Exception ex) { Log.Warn("SimToolbar", $"Notice handler: {ex.Message}"); }
        }
    }
}
