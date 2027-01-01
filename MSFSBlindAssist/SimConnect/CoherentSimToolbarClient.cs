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
    /// closing toggle on the next open reading; <c>Closing</c> (a toggle was started) waits for a
    /// closed reading. A toggle that answered true is never repeated, and one that answered false (its
    /// press may have been delivered) at most once, CloseCheckMs after its start. A press on a closed
    /// panel opens it again, and the pilot cannot see the sim. An OPENING toggle that answered false
    /// is owned the same way, until the panel reads open or its deadline passes with it closed.
    ///
    /// A shown link whose page went away (not connected for CloseCheckMs after it had pushed, while
    /// the toolbar reads the panel open) is dropped and the panel opened again by the same routine,
    /// which never answers the page that died or the one the panel had before an opening toggle.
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

        /// <summary>
        /// The four panels, in the toolbar's row order: the one list, which <see cref="CoherentSimToolbar"/>
        /// hands to the toolbar's reader too.
        /// </summary>
        internal static readonly string[] PanelIds = { "PANEL_WEATHER_REWORKED", "PANEL_CAMERA", "PANEL_ATC", "PANEL_SETTINGS" };

        /// <summary>Said when a press was dropped because the panel's items changed under it.</summary>
        internal const string PressDroppedNotice = "Not pressed: the panel changed. Press it again.";
        /// <summary>Said when a set (a number, a choice, a slider) was dropped the same way.</summary>
        internal const string SetDroppedNotice = "Not set: the panel changed. Set it again.";

        private const string StateTypeConnected = "fbw_efb_connected";
        private const string StateTypeElements = "fbw_efb_elements";

        private readonly ISimToolbar _toolbar;
        private readonly Func<int, ISimPanelLink> _openLink;
        private readonly SimToolbarTimings _timings;
        private readonly Func<int, CancellationToken, Task> _delay;
        private readonly Func<long> _nowMs;
        // The loop's token. Canceled by Dispose once the loop has ended, or when the whole exit time is up.
        private readonly CancellationTokenSource _shutdown = new();

        // ---- Fields other threads touch -------------------------------------------------------

        // The panel the pilot chose. Written by EnqueueCommand (a row press, UI thread) and by the
        // step (forgotten); the step forgets it only while it still holds the ID it gave up on.
        private string? _wantedId;

        // The window is visible. Written by SetActive (UI thread) and Dispose; read by the step. A
        // failed opening is not announced while it is false: hiding is the pilot's own act.
        private volatile bool _active;

        // get_display_elements asked for a push (1). Set by EnqueueCommand, taken by the step's send.
        private int _pushRequested;

        // The shown panel's link, read by EnqueueCommand to forward a panel command at once.
        // Written by the step (and by the exit routine once the loop has ended).
        private volatile ISimPanelLink? _link;

        // The shown link's latest elements push. Written by the link's push handler (the link's
        // thread), only while that link is still the shown one; read by the step and by
        // EnqueueCommand (UI thread). Its data is never changed once pushed. A push the step has
        // not sent yet hands its alert items on to the push that replaces it (CarryUnsentAlerts).
        private volatile LinkPush? _linkPush;

        // The payload last raised to the window. Written by the step's send (the loop); read by
        // EnqueueCommand (UI thread). Never changed once raised.
        private volatile Dictionary<string, string>? _sentToWindow;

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
        // A panel this client is opening and must close if it gives up: one it sent an opening toggle
        // for (whatever the toggle answered), or one whose dead link it dropped. Neither shown nor
        // handed to the leave routine yet. Left over at the start of a step, the step that set it failed.
        private string? _openingId;
        // Panels whose opening toggle this client sent and that no list has read open since, with the
        // clock's milliseconds of that toggle.
        private readonly Dictionary<string, long> _awaitingFirstOpen = new();
        // The owner list: every panel this client must still close, by ID.
        private readonly Dictionary<string, OwnedPanel> _owned = new();
        private int? _heldPageId;
        // Per panel, the page its link was last made on. Stale: that page is not the panel's any more
        // (an opening toggle was sent since, which makes a new page, or the link on it died), so the
        // next search must not answer it though the sim may still list it.
        private readonly Dictionary<string, (int PageId, bool Stale)> _lastPage = new();
        // The clock when the shown link, after its first push, was first seen not connected; null while it answers.
        private long? _linkDownSinceMs;
        // The link push the last payload was built from, so a step can tell a new one.
        private LinkPush? _mergedPush;
        // The clock when the last list that answered was asked for.
        private long _lastListMs;
        // The clock when the shown link was made: its first push is waited for FirstPushMs from then.
        private long _shownSinceMs;
        private int _listFailures;
        private bool _gone;
        private bool _connectedSent;
        private bool _contentPushed;
        private string _lastPushSignature = "";
        private IReadOnlyList<SimPanelInfo> _lastList = Array.Empty<SimPanelInfo>();
        private readonly Dictionary<string, string> _names = new();
        private readonly HashSet<string> _loggedFailures = new();

        private Task? _loopTask;

        private sealed record LinkPush(ISimPanelLink Link, Dictionary<string, string> Data)
        {
            /// <summary>The step put this push in a payload. Set by the step; read by the link's push handler.</summary>
            public volatile bool Sent;
        }

        private enum CloseState
        {
            /// <summary>No closing toggle sent yet: send it on the next open reading.</summary>
            CloseWhenOpen,
            /// <summary>
            /// A closing toggle was started. Whatever it answered it may have been delivered (a lost
            /// answer reads false), so a closed reading settles it, and no further closing toggle goes
            /// out within CloseCheckMs of its start. One that answered true is never repeated; one that
            /// answered false is repeated at most once, on the first open reading after that time.
            /// </summary>
            Closing,
        }

        /// <summary>
        /// A panel this client must still close. <c>AwaitingOpen</c>: left while its opening toggle had
        /// not read open yet, so a closed reading before <c>DeadlineMs</c> does not settle it (the
        /// opening may still land). <c>DeadlineMs</c>: creation, or the last closing toggle's start,
        /// plus CloseCheckMs.
        /// </summary>
        private sealed class OwnedPanel
        {
            public required string Id;
            public CloseState State;
            public bool AwaitingOpen;
            public long DeadlineMs;
            /// <summary>Closing toggles started for it (1 or 2).</summary>
            public int TogglesSent;
            /// <summary>What the last closing toggle answered.</summary>
            public bool LastAnsweredTrue;
            /// <summary>The clock at the last answered list it was settled against.</summary>
            public long SettledMs = long.MinValue;

            /// <summary>
            /// The one repeat allowed (TBAR-13): the only toggle so far answered false, so its press
            /// was perhaps never delivered.
            /// </summary>
            public bool MayRepeat => State == CloseState.Closing && TogglesSent == 1 && !LastAnsweredTrue;

            /// <summary>
            /// A hidden window still reads the toolbar for this entry: until the first list that
            /// answers at or after its deadline (the one that sends the repeat or gives up), and for
            /// at most <paramref name="closeCheckMs"/> past the deadline when none answers.
            /// </summary>
            public bool ReadWhileHidden(long now, int closeCheckMs) =>
                SettledMs < DeadlineMs && now < DeadlineMs + closeCheckMs;
        }

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;

        /// <summary>A sentence to speak; raised off the UI thread.</summary>
        public event Action<string>? Notice;

        /// <summary>The last list of the toolbar's panels answered.</summary>
        public bool IsBridgeConnected => _listAnswered;

        /// <summary>The panel whose page a link holds.</summary>
        internal string? ShownPanelId => _shownId;

        /// <summary>The page a link holds, for another caller of the shared <see cref="CoherentSimToolbar"/> (TBAR-4).</summary>
        internal int? HeldPageId => _heldPageId;

        /// <param name="toolbar">The toolbar page's one caller, shared with the in-sim tablet's Show button (STAB-16).</param>
        internal CoherentSimToolbarClient(CoherentSimToolbar toolbar)
            : this(toolbar, id => CoherentPmdgEfbClient.ForSimPanel(id), new SimToolbarTimings())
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
                        Volatile.Write(ref _wantedId, id);
                        Wake();
                        return;
                    }
                    ForwardItemCommand(command, payload);
                    return;
                case "set_element_value":
                    ForwardItemCommand(command, payload);
                    return;
                case "get_display_elements":
                    Interlocked.Exchange(ref _pushRequested, 1);
                    _link?.EnqueueCommand(command, payload);
                    Wake();
                    return;
            }
        }

        /// <summary>
        /// A press or a set on a panel item goes to the link only when the item with that index is the
        /// same one (<see cref="SameItem"/>: the same type, and the same key where both carry one, else
        /// the same text with neither keyed) in what the window was last sent and in the reader's newest push.
        /// The reader numbers its items afresh on every full read, and the window names an item by
        /// that number alone, so between a reader's push and the window's next payload the number can
        /// name another control. Such a command is dropped and said (the window has already said
        /// "Activating" for a press: <see cref="PressDroppedNotice"/>, <see cref="SetDroppedNotice"/>),
        /// and the window is sent the newest items at once. Runs on the UI thread: it reads the two
        /// snapshots only.
        /// </summary>
        private void ForwardItemCommand(string command, Dictionary<string, string>? payload)
        {
            var link = _link;
            if (link == null) return;
            string index = payload != null && payload.TryGetValue("index", out var i) ? i.Trim() : "";
            var push = _linkPush;
            var shown = _sentToWindow;
            var inWindow = shown == null ? null : ItemAt(shown, index);
            var inReader = push == null || !ReferenceEquals(push.Link, link) ? null : ItemAt(push.Data, index);
            if (inWindow == null || inReader == null || !SameItem(inWindow.Value, inReader.Value))
            {
                Log.Debug("SimToolbar", $"{command} dropped: item {index} is not the same in the window and in the reader's newest push");
                RaiseNotice(command == "set_element_value" ? SetDroppedNotice : PressDroppedNotice);
                Interlocked.Exchange(ref _pushRequested, 1);
                Wake();
                return;
            }
            link.EnqueueCommand(command, payload);
            Log.Debug("SimToolbar", ForwardedLine(command, index, inWindow.Value, payload));
        }

        /// <summary>
        /// The debug.log line for a press or a set handed to the panel's reader: the command, the
        /// item's index, text and type (and its key, where it has one: a keyed item's text holds a
        /// value that changes), and for a set the value the window sent. What the reader then says is
        /// logged when its push arrives (<see cref="AlertTexts"/>).
        /// </summary>
        internal static string ForwardedLine(string command, string index, (string Text, string Type, string Key) item,
            Dictionary<string, string>? payload)
        {
            string kind = item.Key.Length > 0 ? $"{item.Type}, key {item.Key}" : item.Type;
            string line = $"{command} forwarded: item {index} \"{item.Text}\" ({kind})";
            if (command != "set_element_value") return line;
            string value = payload != null && payload.TryGetValue("value", out var v) ? v : "";
            return $"{line}, value \"{value}\"";
        }

        /// <summary>
        /// The sentences a reader's push says: the texts of its alert items (kind "alert": a refused
        /// number or time, a time's read-back, the live weather state after a tab press), in order.
        /// </summary>
        internal static List<string> AlertTexts(Dictionary<string, string> data)
        {
            var texts = new List<string>();
            if (!data.TryGetValue("count", out var c)
                || !int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out int count)) return texts;
            for (int i = 0; i < count; i++)
            {
                string p = "items." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (data.TryGetValue(p + "kind", out var kind) && kind == "alert"
                    && data.TryGetValue(p + "text", out var text) && text.Length > 0) texts.Add(text);
            }
            return texts;
        }

        /// <summary>
        /// The debug.log line for a closing press, whatever it answered. At exit nothing reads the
        /// toolbar again, so no "Closed" line follows there: this line is the record.
        /// </summary>
        internal static string ClosingLine(string id, bool answered) => answered
            ? $"Closing {id}: the toolbar press answered true"
            : $"Closing {id}: the toolbar press answered false (perhaps not delivered, perhaps its answer was lost)";

        /// <summary>
        /// Two views of an item are the same one when their types are equal and either both carry a
        /// non-empty key and the keys are equal (the text is not compared: a keyed button holds its
        /// value in its label), or neither carries a key and their texts are equal.
        /// </summary>
        private static bool SameItem((string Text, string Type, string Key) a, (string Text, string Type, string Key) b)
        {
            if (a.Type != b.Type) return false;
            if (a.Key.Length > 0 || b.Key.Length > 0) return a.Key.Length > 0 && b.Key.Length > 0 && a.Key == b.Key;
            return a.Text == b.Text;
        }

        /// <summary>The text, type and key (empty when it has none) of the item with this aidx in a pushed payload; null when it holds none.</summary>
        private static (string Text, string Type, string Key)? ItemAt(Dictionary<string, string> data, string aidx)
        {
            if (aidx.Length == 0 || !data.TryGetValue("count", out var c)
                || !int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out int count)) return null;
            for (int i = 0; i < count; i++)
            {
                string p = "items." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!data.TryGetValue(p + "aidx", out var a) || a != aidx) continue;
                data.TryGetValue(p + "text", out var text);
                data.TryGetValue(p + "type", out var type);
                data.TryGetValue(p + "key", out var key);
                return (text ?? "", type ?? "", key ?? "");
            }
            return null;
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
        /// Closes every panel this client owns, returning within ExitCloseMs in every case. Once
        /// shutdown is marked the running step starts nothing new, so all it can still be doing is
        /// finishing a toolbar call, perhaps the closing toggle: it gets the time until it ends, up to
        /// the whole of ExitCloseMs, and nothing is canceled before that time is up. The exit routine
        /// gets what is left, and its token is canceled before Dispose returns, so nothing is sent after.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            Wake();

            var clock = Stopwatch.StartNew();
            int Remaining() => Math.Max(0, _timings.ExitCloseMs - (int)clock.ElapsedMilliseconds);

            if (_loopTask is Task loop && !WaitQuietly(loop, Remaining()))
            {
                // The whole time is up and the step is still in a call: cancel it (the step then sends
                // nothing more) and free the page; there is no time left to close anything.
                _shutdown.Cancel();
                Log.Warn("SimToolbar", "Exit: the toolbar loop did not stop in time; its panels are left as they are.");
                try { _link?.Dispose(); } catch (Exception ex) { Log.Warn("SimToolbar", $"Exit: link dispose: {ex.Message}"); }
                return;
            }
            _shutdown.Cancel();
            if (_shownId == null && _openingId == null && !HasPendingToggle()) return;

            // The exit routine's own token: canceled here, synchronously, before Dispose returns, and
            // disposed only once the routine has ended.
            var exitCts = new CancellationTokenSource();
            var exit = Task.Run(() => ExitAsync(exitCts.Token));
            if (!WaitQuietly(exit, Remaining()))
                Log.Warn("SimToolbar", $"Exit: closing the panels did not finish within {_timings.ExitCloseMs} ms.");
            exitCts.Cancel();
            _ = exit.ContinueWith(_ => exitCts.Dispose(), TaskScheduler.Default);
        }

        /// <summary>
        /// Every panel this client owns gets its closing toggle on an open reading, by the same settle
        /// as a step (no closing toggle within CloseCheckMs of the last one's start): the list is read
        /// every PollMs while one may still need a toggle. The token is checked before every call.
        /// </summary>
        private async Task ExitAsync(CancellationToken ct)
        {
            // The dropped link's page stays named as held on these calls, as in a leave.
            int? held = _heldPageId;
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
            while (!ct.IsCancellationRequested && HasPendingToggle())
            {
                var list = await _toolbar.ListAsync(held, ct);
                if (ct.IsCancellationRequested) return;
                if (list != null)
                {
                    Observe(list);
                    await SettleOwnedAsync(list, held, skipWanted: null, ct);
                    if (!HasPendingToggle()) return;
                }
                if (ct.IsCancellationRequested) return;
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

            // Before anything else: a panel the last step was opening and then failed on.
            await LeaveFailedOpeningAsync(ct);

            // 1. Not active: leave the shown panel, forget the wanted one.
            if (!_active)
            {
                await LeaveWhileHiddenAsync(ct);
                return;
            }

            // A step with nothing to decide but the shown link's new push skips 2 to 4: the window gets
            // the reader's items one toolbar call sooner, and its item numbers are stale that much shorter.
            if (!OnlyALinkPushToMerge())
            {
                // 2. The toolbar's list. (A CloseWhenOpen entry on the wanted panel is kept, unsettled,
                // until the opening takes the panel: closing it here would close what is being opened.)
                var list = await ReadListAsync(ct);
                if (list == null || _disposed) return;

                // 3. The shown panel closed in the sim, or its link's page went away.
                DropShownIfClosed(list);
                DropDeadLink(list);

                // 4. A wanted panel that is not the shown one.
                await OpenWantedAsync(list, ct);
                if (_disposed) return;
            }

            // 5. A shown panel whose reader never filled, keeps being refused, or reads another page.
            await DropBrokenLinkAsync(CurrentPush(), ct);
            if (_disposed) return;

            // 6. The merged payload.
            PushPayload(CurrentPush());
        }

        /// <summary>
        /// The step has only the shown link's new push to put in the window: the shown panel is the
        /// wanted one and a list has read it open, no panel is owned, and the last list answered less
        /// than ListIntervalMs ago. Anything else (a choice, a panel to close, an opening not yet read
        /// open, an older list) reads the toolbar afresh, and whatever decides a toggle always does (TBAR-13).
        /// </summary>
        private bool OnlyALinkPushToMerge()
        {
            if (_shownId is not string shown || _stepWanted != shown) return false;
            if (_owned.Count > 0 || _awaitingFirstOpen.Count > 0) return false;
            if (!_listAnswered || _nowMs() - _lastListMs >= _timings.ListIntervalMs) return false;
            var push = CurrentPush();
            return push != null && !ReferenceEquals(push, _mergedPush);
        }

        /// <summary>
        /// A step failed or was canceled while opening a panel it owned (<c>_openingId</c>): leave it
        /// now. Still the pilot's choice, it counts as not opened (as running out does), so it is not
        /// opened again.
        /// </summary>
        private async Task LeaveFailedOpeningAsync(CancellationToken ct)
        {
            if (_openingId is not string failed) return;
            _openingId = null;
            Log.Info("SimToolbar", $"Leaving {failed}: the step opening it failed");
            if (_stepWanted == failed) await CouldNotOpenAsync(failed, ct);
            else await LeaveAsync(failed, ct);
        }

        /// <summary>
        /// Step 1. Lists only to leave a panel, or for an owner-list entry that
        /// <see cref="OwnedPanel.ReadWhileHidden"/>: up to the first list that answers at or after its
        /// deadline, so a false-answered closing toggle gets its one repeat, and a panel that stayed
        /// open is said so, with the window hidden. After that an entry stays without polling, for the
        /// next list that answers.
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
            foreach (var entry in _owned.Values)
                if (entry.ReadWhileHidden(now, _timings.CloseCheckMs)) { polling = true; break; }
            if (!polling) return;
            var list = await _toolbar.ListAsync(_heldPageId, ct);
            if (list == null) return;
            Observe(list);
            await SettleOwnedAsync(list, _heldPageId, skipWanted: null, ct);
        }

        /// <summary>Step 2. Null when the toolbar was not reached; the third such in a row: <see cref="ToolbarGone"/>.</summary>
        private async Task<IReadOnlyList<SimPanelInfo>?> ReadListAsync(CancellationToken ct)
        {
            long asked = _nowMs();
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
            _lastListMs = asked;
            Observe(list);
            await SettleOwnedAsync(list, _heldPageId, _stepWanted, ct);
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
                if (_active) RaiseNotice($"Could not open the {NameOf(wanted)} panel.");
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

        /// <summary>
        /// Step 3, second half. A link that has pushed and then is not connected for CloseCheckMs,
        /// while the toolbar reads its panel open, holds a page that is gone (the sim replaced it):
        /// it would show old items for good and send every press nowhere. The link is dropped and
        /// the panel, still the wanted one, goes through step 4 again: it reads open, so no toggle;
        /// the search never answers the dead page; running out is the opening's own failure. The
        /// panel stays this client's to close throughout (<c>_openingId</c>).
        /// </summary>
        private void DropDeadLink(IReadOnlyList<SimPanelInfo> list)
        {
            if (_shownId is not string shown || _link is not ISimPanelLink link) return;
            if (CurrentPush() == null || link.IsBridgeConnected)
            {
                _linkDownSinceMs = null;
                return;
            }
            long now = _nowMs();
            _linkDownSinceMs ??= now;
            if (now - _linkDownSinceMs.Value < _timings.CloseCheckMs) return;
            // Another panel was chosen: step 4 leaves this one as any shown panel.
            if (_stepWanted != shown) return;
            if (Find(list, shown) is not { IsOpen: true }) return;

            int? dead = _heldPageId;
            Log.Info("SimToolbar", $"{shown}: the link on page {dead} stopped answering; looking for the panel's page again");
            DropLink();
            if (dead is int page) _lastPage[shown] = (page, Stale: true);
            _openingId = shown;
        }

        /// <summary>Step 4: leave the shown panel, then open the wanted one.</summary>
        private async Task OpenWantedAsync(IReadOnlyList<SimPanelInfo> list, CancellationToken ct)
        {
            string? wanted = _stepWanted;
            if (wanted == null || wanted == _shownId) return;
            // Still closing from an earlier leave: neither toggled nor shown until that settles. When
            // the leave below settles it, the step's list is stale for it: the next step reads afresh.
            if (IsClosing(wanted))
            {
                if (_shownId is string closingShown) await LeaveAsync(closingShown, ct);
                return;
            }
            if (_shownId is string shown) await LeaveAsync(shown, ct);
            if (_disposed) return;

            var info = Find(list, wanted);
            if (info == null)
            {
                // Its button left the toolbar since the row was shown.
                if (_active) RaiseNotice($"Could not open the {NameOf(wanted)} panel.");
                ForgetWanted(wanted);
                return;
            }

            // The window says so for the whole search (the left panel's items are gone with its link).
            PushPayload(null);

            if (!info.IsOpen)
            {
                if (ToggledOpenRecently(wanted))
                    TakeOpening(wanted);            // toggled already: its state has not turned yet
                else
                {
                    bool answered = await _toolbar.ToggleAsync(wanted, _heldPageId, ct);
                    // Ours to close from this moment, link or no link, whatever the toggle answered: a
                    // false answer may be a delivered press whose answer was lost. One that was never
                    // delivered leaves a panel that never reads open, cleared at its deadline untoggled.
                    TakeOpening(wanted);
                    _awaitingFirstOpen[wanted] = _nowMs();
                    // A toggle on a closed panel makes a new page: the one last held is not it.
                    if (_lastPage.TryGetValue(wanted, out var last)) _lastPage[wanted] = (last.PageId, Stale: true);
                    if (!answered)
                        Log.Warn("SimToolbar", $"Opening {wanted}: the toolbar press answered false (perhaps not delivered, perhaps its answer was lost)");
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
                if (await _toolbar.FindPanelPageAsync(info.Name, StalePageOf(wanted), ct) is int pageId)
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

        /// <summary>
        /// The opening has taken the panel: <c>_openingId</c> owns it now, so a pending CloseWhenOpen
        /// entry, kept unsettled until here so that the panel was never without an owner, is dropped.
        /// </summary>
        private void TakeOpening(string id)
        {
            _openingId = id;
            DropPendingEntry(id);
        }

        /// <summary>
        /// The page a search for this panel must not answer: the one last held for it, once an opening
        /// toggle was sent since or its link died. Null for a panel that was open already and never
        /// lost its link: its page may be the very one last held.
        /// </summary>
        private int? StalePageOf(string id) =>
            _lastPage.TryGetValue(id, out var last) && last.Stale ? last.PageId : null;

        private void DropPendingEntry(string id)
        {
            if (_owned.TryGetValue(id, out var entry) && entry.State == CloseState.CloseWhenOpen)
            {
                _owned.Remove(id);
                Log.Info("SimToolbar", $"{id} chosen again: the opening takes over its pending close");
            }
        }

        /// <summary>Toggled open by this client within CloseCheckMs, and not read open since.</summary>
        private bool ToggledOpenRecently(string id) =>
            _awaitingFirstOpen.TryGetValue(id, out long toggledMs) && _nowMs() < toggledMs + _timings.CloseCheckMs;

        private void ShowPanel(string id, int pageId)
        {
            // Held from this moment, before the link's first connection, so no toolbar call probes the page.
            _heldPageId = pageId;
            _lastPage[id] = (pageId, Stale: false);
            var link = _openLink(pageId);
            link.StateUpdated += (_, e) => OnLinkPush(link, e);
            _shownId = id;
            _shownSinceMs = _nowMs();
            _linkDownSinceMs = null;
            _link = link;
            _openingId = null;                      // the link exists: it is the shown panel now
            DropPendingEntry(id);
            link.Start();
            link.SetActive(true);
            Log.Info("SimToolbar", $"Showing {id} on page {pageId}");
        }

        private void OnLinkPush(ISimPanelLink link, EFBStateUpdateEventArgs e)
        {
            if (e.Type != StateTypeElements || !ReferenceEquals(link, _link)) return;
            var data = e.Data;
            // An alert is in one reader pass only, so each is logged once, from the push it came in.
            foreach (string said in AlertTexts(data)) Log.Debug("SimToolbar", $"The reader says: {said}");
            if (_linkPush is LinkPush older && ReferenceEquals(older.Link, link) && !older.Sent)
                data = CarryUnsentAlerts(older.Data, data);
            _linkPush = new LinkPush(link, data);
            Wake();
        }

        /// <summary>
        /// The reader puts an alert (a refused number or time, a time's read-back) in ONE pass, and a
        /// step can take longer than the link's poll, so a push the step never sent would take its
        /// alerts with it. They are carried into the push that replaces it: its alert items (kind
        /// "alert") first, each with its own key, then the newer push's items. Carrying one twice does
        /// no harm, since the window knows an alert by its key and text. Returns <paramref name="newer"/>
        /// itself when there is nothing to carry.
        /// </summary>
        internal static Dictionary<string, string> CarryUnsentAlerts(Dictionary<string, string> older, Dictionary<string, string> newer)
        {
            var inv = CultureInfo.InvariantCulture;
            static int CountOf(Dictionary<string, string> d) =>
                d.TryGetValue("count", out var c) && int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
            static bool IsAlert(Dictionary<string, string> d, string prefix) =>
                d.TryGetValue(prefix + "kind", out var kind) && kind == "alert";

            int newerCount = CountOf(newer);
            var held = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < newerCount; i++)
            {
                string p = "items." + i.ToString(inv) + ".";
                if (IsAlert(newer, p) && newer.TryGetValue(p + "key", out var key)) held.Add(key);
            }

            var carried = new List<string>();
            int olderCount = CountOf(older);
            for (int i = 0; i < olderCount; i++)
            {
                string p = "items." + i.ToString(inv) + ".";
                if (IsAlert(older, p) && !(older.TryGetValue(p + "key", out var key) && held.Contains(key))) carried.Add(p);
            }
            if (carried.Count == 0) return newer;

            var data = new Dictionary<string, string>(newer.Count + carried.Count * 12);
            foreach (var kv in newer)
                data[ShiftItemKey(kv.Key, carried.Count) ?? kv.Key] = kv.Value;
            for (int at = 0; at < carried.Count; at++)
            {
                string to = "items." + at.ToString(inv) + ".";
                foreach (var kv in older)
                    if (kv.Key.StartsWith(carried[at], StringComparison.Ordinal)) data[to + kv.Key.Substring(carried[at].Length)] = kv.Value;
            }
            data["count"] = (newerCount + carried.Count).ToString(inv);
            return data;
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
            // By the clock, never by steps: every wake runs a step (F5, the window's own refresh after a press).
            if (push == null && _nowMs() - _shownSinceMs >= _timings.FirstPushMs) why = "no push";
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
            if (_active) RaiseNotice($"Could not open the {NameOf(id)} panel.");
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
            // The panel being left is never skipped, even while it is still the step's choice.
            await SettleOwnedAsync(list, held, _stepWanted == id ? null : _stepWanted, ct);
        }

        /// <summary>
        /// Puts the panel in the owner list as <c>CloseWhenOpen</c> (keeping an entry it already has);
        /// false when it is already <c>Closing</c>, whose toggle is never sent again from here.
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
        /// Settles the owner list against a list that answered. Not on it any more: cleared (no button
        /// left to press). <c>CloseWhenOpen</c>: reads open, the closing toggle; reads closed, cleared,
        /// except one awaiting its opening, which stays until its deadline. <c>Closing</c>: reads
        /// closed, cleared; reads open within CloseCheckMs of the last toggle's start, kept; after it,
        /// the one repeat a false answer allows, or else cleared with "<name> panel did not close.".
        /// <paramref name="skipWanted"/>: the panel the step is opening, whose CloseWhenOpen entry
        /// waits for the opening to take it and gets no closing toggle (that would close the panel
        /// being opened).
        /// </summary>
        private async Task SettleOwnedAsync(IReadOnlyList<SimPanelInfo> list, int? held, string? skipWanted, CancellationToken ct)
        {
            if (_owned.Count == 0) return;
            foreach (var entry in _owned.Values.ToList())
            {
                if (entry.State == CloseState.CloseWhenOpen && entry.Id == skipWanted) continue;
                var info = Find(list, entry.Id);
                if (info == null)
                {
                    _owned.Remove(entry.Id);
                    Log.Warn("SimToolbar", $"{entry.Id} is no longer on the toolbar");
                    continue;
                }
                long now = _nowMs();
                entry.SettledMs = now;
                if (entry.State == CloseState.CloseWhenOpen)
                {
                    if (info.IsOpen) await SendCloseToggleAsync(entry, held, ct);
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
                else if (now < entry.DeadlineMs) { }   // within CloseCheckMs of the last toggle's start
                else if (entry.MayRepeat) await SendCloseToggleAsync(entry, held, ct);
                else
                {
                    _owned.Remove(entry.Id);
                    Log.Warn("SimToolbar", $"{entry.Id} still open after its close: state {info.State}");
                    RaiseNotice($"{NameOf(entry.Id)} panel did not close.");
                }
            }
        }

        /// <summary>
        /// The closing toggle, the only place one is sent. Whatever it answers the entry becomes
        /// <c>Closing</c> from the toggle's START: a false answer may be a delivered press whose answer
        /// was lost. A toggle that throws (it never reached the toolbar) leaves the entry as it was.
        /// Nothing is sent once the token is canceled.
        /// </summary>
        private async Task SendCloseToggleAsync(OwnedPanel entry, int? held, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return;
            long started = _nowMs();
            bool answered = await _toolbar.ToggleAsync(entry.Id, held, ct);
            entry.State = CloseState.Closing;
            entry.TogglesSent++;
            entry.LastAnsweredTrue = answered;
            entry.DeadlineMs = started + _timings.CloseCheckMs;
            if (answered) Log.Info("SimToolbar", ClosingLine(entry.Id, answered));
            else Log.Warn("SimToolbar", ClosingLine(entry.Id, answered));
        }

        /// <summary>An entry a later open reading may still give a closing toggle.</summary>
        private bool HasPendingToggle()
        {
            foreach (var entry in _owned.Values)
                if (entry.State == CloseState.CloseWhenOpen || entry.MayRepeat) return true;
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
            _linkDownSinceMs = null;
            _mergedPush = null;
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
            // A push not seen before shows the link answered since the last payload.
            if (push != null && !ReferenceEquals(push, _mergedPush)) _linkDownSinceMs = null;
            _mergedPush = push;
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
                push.Sent = true;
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
            _sentToWindow = data;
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
