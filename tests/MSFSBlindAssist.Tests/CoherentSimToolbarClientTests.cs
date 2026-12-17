using System.Diagnostics;
using System.Globalization;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The panel lifecycle of <see cref="CoherentSimToolbarClient"/>, through a fake toolbar (a toggle
/// flips Invisible and Detached) and fake links (one per page a panel is found on). The fake toolbar
/// lists four panels; one test adds Basic controls as a fifth. Every step is driven by hand and
/// every wait returns at once: nothing here reaches the debugger.
/// </summary>
public class CoherentSimToolbarClientTests
{
    private const string Weather = "PANEL_WEATHER_REWORKED";
    private const string Camera = "PANEL_CAMERA";
    private const string Atc = "PANEL_ATC";
    private const string Custom = "PANEL_SETTINGS";

    private sealed class FakePanel
    {
        public string Name = "";
        public string State = "Invisible";
        public int PageId;
        public bool PageAppears = true;
        /// <summary>
        /// A page of an earlier opening that the sim still lists, whatever the panel's state. It is
        /// listed first: a search that does not ignore it is answered with it.
        /// </summary>
        public int? StalePageId;
        /// <summary>The panel has been open: a toggle that opens it again gives it a new page (PageId + 10), as the sim does.</summary>
        public bool HadPage;
        public bool IsOpen => new SimPanelInfo("", Name, State).IsOpen;
        /// <summary>The state a toggle set that the toolbar does not show yet, and the lists left until it does.</summary>
        public string? TurningTo;
        public int ListsUntilTurn;
        /// <summary>The sim takes this panel's toggles (they answer true) but its state never changes.</summary>
        public bool IgnoresToggles;
        /// <summary>This panel's own state lag, in place of <see cref="FakeToolbar.StateLag"/>.</summary>
        public int? Lag;
    }

    /// <summary>A call the test holds open: it waits for <see cref="Release"/> or its token's cancel.</summary>
    private sealed class Gate
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Completed once a call is waiting at the gate.</summary>
        public readonly TaskCompletionSource Reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => _released.TrySetResult();

        /// <summary>True when released; false when the token was canceled first.</summary>
        public async Task<bool> PassAsync(CancellationToken ct)
        {
            Reached.TrySetResult();
            var canceled = new TaskCompletionSource();
            using (ct.Register(() => canceled.TrySetResult()))
                await Task.WhenAny(_released.Task, canceled.Task);
            return _released.Task.IsCompleted && !ct.IsCancellationRequested;
        }
    }

    private sealed class FakeToolbar : ISimToolbar
    {
        public readonly List<(string Id, FakePanel Panel)> Panels = new();
        public readonly List<string> Toggles = new();
        public readonly List<int?> ListHelds = new();
        public readonly List<int?> ToggleHelds = new();
        public readonly List<string> Finds = new();
        /// <summary>The page id each search in <see cref="Finds"/> was told to ignore.</summary>
        public readonly List<int?> FindIgnores = new();
        private readonly List<string> _events;
        /// <summary>False: every list answers null (the toolbar page not reached).</summary>
        public bool Reachable = true;
        /// <summary>Set: every call waits on it, whatever its token says.</summary>
        public TaskCompletionSource? Hang;
        /// <summary>A toggled panel's state turns only on the StateLag-th list after the toggle (0: at once).</summary>
        public int StateLag;
        /// <summary>The next this many FindPanelPageAsync calls throw.</summary>
        public int FindThrows;
        /// <summary>The next this many toggles reach the toolbar but are not delivered: they answer false.</summary>
        public int TogglesRefused;
        /// <summary>The next this many toggles are delivered (the state turns) but their answer is lost: false.</summary>
        public int TogglesLost;
        /// <summary>Calls that ended because their token was canceled.</summary>
        public int CanceledCalls;
        /// <summary>The first list (or toggle) for which the predicate holds waits at the gate.</summary>
        public volatile Func<bool>? HoldListWhen, HoldToggleWhen;
        /// <summary>Lists answered null because the toolbar was not reachable.</summary>
        public int UnreachableAnswers;
        public readonly Gate ListGate = new(), ToggleGate = new();
        private int _listCount;
        /// <summary>Lists asked for, readable from another thread.</summary>
        public int ListCount => Volatile.Read(ref _listCount);

        public FakeToolbar(List<string> events)
        {
            _events = events;
            Add(Weather, "Weather", 11);
            Add(Camera, "Camera", 12);
            Add(Atc, "Communication", 13);
            Add(Custom, "Custom Toolbar", 14);
        }

        private void Add(string id, string name, int page) => Panels.Add((id, new FakePanel { Name = name, PageId = page }));

        public FakePanel this[string id] => Panels.First(p => p.Id == id).Panel;

        // As the real toolbar: a canceled call answers null (a list) or false (a toggle, not sent).
        public async Task<IReadOnlyList<SimPanelInfo>?> ListAsync(int? heldPageId, CancellationToken ct)
        {
            ListHelds.Add(heldPageId);
            Interlocked.Increment(ref _listCount);
            if (Hang != null) await Hang.Task;
            if (ct.IsCancellationRequested) { Interlocked.Increment(ref CanceledCalls); return null; }
            if (HoldListWhen != null && HoldListWhen())
            {
                HoldListWhen = null;
                if (!await ListGate.PassAsync(ct)) { Interlocked.Increment(ref CanceledCalls); return null; }
            }
            if (!Reachable) { Interlocked.Increment(ref UnreachableAnswers); return null; }
            foreach (var (_, panel) in Panels)
                if (panel.TurningTo != null && --panel.ListsUntilTurn <= 0)
                {
                    panel.State = panel.TurningTo;
                    panel.TurningTo = null;
                }
            return Panels.Select(p => new SimPanelInfo(p.Id, p.Panel.Name, p.Panel.State)).ToList();
        }

        public async Task<bool> ToggleAsync(string panelId, int? heldPageId, CancellationToken ct)
        {
            if (Hang != null) await Hang.Task;
            if (ct.IsCancellationRequested) { Interlocked.Increment(ref CanceledCalls); return false; }
            if (HoldToggleWhen != null && HoldToggleWhen())
            {
                HoldToggleWhen = null;
                if (!await ToggleGate.PassAsync(ct)) { Interlocked.Increment(ref CanceledCalls); return false; }
            }
            // Every toggle that reached the toolbar is recorded, whatever it answers.
            Toggles.Add(panelId);
            ToggleHelds.Add(heldPageId);
            _events.Add("toggle:" + panelId);
            if (TogglesRefused > 0) { TogglesRefused--; return false; }
            bool answer = true;
            if (TogglesLost > 0) { TogglesLost--; answer = false; }
            var panel = this[panelId];
            if (panel.IgnoresToggles) return answer;
            bool open = panel.TurningTo != null ? panel.TurningTo != "Invisible" : panel.IsOpen;
            string next = open ? "Invisible" : "Detached";
            if (!open && panel.HadPage) panel.PageId += 10;
            panel.HadPage = true;
            int lag = panel.Lag ?? StateLag;
            if (lag <= 0) { panel.State = next; panel.TurningTo = null; }
            else { panel.TurningTo = next; panel.ListsUntilTurn = lag; }
            return answer;
        }

        public async Task<int?> FindPanelPageAsync(string shownName, int? ignorePageId, CancellationToken ct)
        {
            if (Hang != null) await Hang.Task;
            if (FindThrows > 0) { FindThrows--; throw new InvalidOperationException("find failed"); }
            Finds.Add(shownName);
            FindIgnores.Add(ignorePageId);
            foreach (var (_, panel) in Panels)
            {
                if (panel.Name != shownName) continue;
                if (panel.StalePageId is int stale && stale != ignorePageId) return stale;
                if (panel.IsOpen && panel.PageAppears && panel.PageId != ignorePageId) return panel.PageId;
            }
            return null;
        }
    }

    private sealed class FakeLink : ISimPanelLink
    {
        public readonly int PageId;
        private readonly List<string> _events;
        public bool Started;
        public bool Disposed;
        /// <summary>False: the link reports not connected, as the real one does once its page is gone.</summary>
        public bool Connected = true;
        public readonly List<bool> ActiveCalls = new();
        public readonly List<(string Command, Dictionary<string, string>? Payload)> Commands = new();

        public FakeLink(int pageId, List<string> events) { PageId = pageId; _events = events; }

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;
        public bool IsBridgeConnected => Started && !Disposed && Connected;
        public bool SimKeepsRefusing { get; set; }
        public void Start() => Started = true;
        public void SetActive(bool active) => ActiveCalls.Add(active);
        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null) => Commands.Add((command, payload));
        public void Dispose() { Disposed = true; _events.Add("dispose:" + PageId); }

        /// <summary>A reader push: one plain text item per string.</summary>
        public void Push(string page, params string[] texts)
        {
            var data = new Dictionary<string, string>
            {
                ["count"] = texts.Length.ToString(CultureInfo.InvariantCulture),
                ["page"] = page,
            };
            for (int i = 0; i < texts.Length; i++)
            {
                data[$"items.{i}.aidx"] = (i + 1).ToString(CultureInfo.InvariantCulture);
                data[$"items.{i}.text"] = texts[i];
                data[$"items.{i}.kind"] = "text";
                data[$"items.{i}.clickable"] = "false";
            }
            PushRaw(data);
        }

        public void PushRaw(Dictionary<string, string> data) =>
            StateUpdated?.Invoke(this, new EFBStateUpdateEventArgs { Type = "fbw_efb_elements", Data = data });
    }

    // The exit bound is real time, and a busy runner's thread pool can start the exit routine late. A
    // test that asserts what the exit routine did gives its rig this bound: Dispose stops waiting as
    // soon as the routine ends, so it costs nothing when the routine ends by itself.
    private const int ExitEndsByItselfMs = 10_000;

    // For a test whose exit cannot end by itself (the toolbar hangs), so Dispose waits out the whole
    // bound. The exit routine frees the link before its first toolbar call, so it only has to start
    // within the bound: long enough for a busy runner's thread pool to start it.
    private const int ExitHungMs = 3_000;

    // What a Dispose may take past its exit bound before a test calls it unbounded: real time on a
    // shared thread pool, so far more than a busy runner's stalls and far less than a hang.
    private const int ExitSlackMs = 7_000;

    private sealed class Rig : IDisposable
    {
        public readonly List<string> Events = new();
        public readonly FakeToolbar Toolbar;
        public readonly List<FakeLink> Links = new();
        public readonly List<string> Notices = new();
        public readonly List<Dictionary<string, string>> Pushes = new();
        public int ConnectedPushes;
        /// <summary>Runs inside every wait between two looks for a panel's page.</summary>
        public Action? OnDelay;
        public long Now = 1_000_000;
        public readonly CoherentSimToolbarClient Client;

        /// <param name="timings">Default: the real ones, with a 200 ms exit bound so a test's own
        /// dispose never waits long on a panel left to close.</param>
        /// <param name="loopDelay">For tests that run the real loop: every wait yields for 1 ms
        /// instead of returning at once.</param>
        public Rig(SimToolbarTimings? timings = null, bool loopDelay = false)
        {
            Toolbar = new FakeToolbar(Events);
            Func<int, CancellationToken, Task> delay = loopDelay
                ? (_, _) => { OnDelay?.Invoke(); return Task.Delay(1); }
                : (_, _) => { OnDelay?.Invoke(); return Task.CompletedTask; };
            Client = new CoherentSimToolbarClient(Toolbar,
                id => { var link = new FakeLink(id, Events); Links.Add(link); return link; },
                timings ?? new SimToolbarTimings(ExitCloseMs: 200),
                delay,
                () => Interlocked.Read(ref Now));
            Client.Notice += Notices.Add;
            Client.StateUpdated += (_, e) =>
            {
                if (e.Type == "fbw_efb_elements") Pushes.Add(e.Data);
                else if (e.Type == "fbw_efb_connected") ConnectedPushes++;
            };
            Client.SetActive(true);
        }

        public Dictionary<string, string> Last => Pushes[^1];
        public string Item(int i, string field) => Last[$"items.{i}.{field}"];
        public FakeLink Link => Links[^1];
        public Task Step() => Client.StepAsync();

        public static int Aidx(string id) =>
            CoherentSimToolbarClient.PanelButtonIdxBase + 1 + Array.IndexOf(CoherentSimToolbarClient.PanelIds, id);

        public void Click(string id) => Click(Aidx(id));

        public void Click(int aidx) => Client.EnqueueCommand("click_display_element",
            new Dictionary<string, string> { ["index"] = aidx.ToString(CultureInfo.InvariantCulture) });

        /// <summary>Chooses the panel, lets it open and its reader fill with two items.</summary>
        public async Task Show(string id)
        {
            Click(id);
            await Step();
            Link.Push(id, "first", "second");
            await Step();
        }

        public void Dispose() => Client.Dispose();
    }

    [Fact]
    public async Task Opening_the_window_presses_nothing()
    {
        using var rig = new Rig();
        await rig.Step();

        Assert.Empty(rig.Toolbar.Toggles);
        Assert.Equal(1, rig.ConnectedPushes);
        Assert.Equal("Panels", rig.Last["page"]);
        Assert.Equal("5", rig.Last["count"]);
        Assert.Equal("Weather", rig.Item(0, "text"));
        Assert.Equal("Camera", rig.Item(1, "text"));
        Assert.Equal("Communication", rig.Item(2, "text"));
        Assert.Equal("Custom Toolbar", rig.Item(3, "text"));
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
        Assert.Equal("static", rig.Item(4, "kind"));
        Assert.Equal("false", rig.Item(4, "clickable"));
        Assert.Equal("0", rig.Item(4, "aidx"));
        Assert.True(rig.Client.IsBridgeConnected);
    }

    [Fact]
    public async Task Choosing_a_panel_opens_it_and_shows_its_items()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        Assert.Equal("Opening Camera…", rig.Item(4, "text"));

        rig.Link.Push(Camera, "Zoom", "Drone");
        await rig.Step();

        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Equal("6", rig.Last["count"]);
        Assert.Equal("Panels", rig.Last["page"]);
        Assert.Equal("Camera (current page)", rig.Item(1, "text"));
        Assert.Equal("Zoom", rig.Item(4, "text"));
        Assert.Equal("Drone", rig.Item(5, "text"));
        Assert.Single(rig.Links);
        Assert.Equal(12, rig.Link.PageId);
        Assert.True(rig.Link.Started);
        Assert.Equal(new[] { true }, rig.Link.ActiveCalls);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task Row_buttons_keep_their_key_and_reserved_idx()
    {
        using var rig = new Rig();
        await rig.Step();
        void AssertRow()
        {
            Assert.Equal("panel:PANEL_CAMERA", rig.Item(1, "key"));
            Assert.Equal("tab", rig.Item(1, "kind"));
            Assert.Equal("true", rig.Item(1, "clickable"));
            Assert.Equal("980002", rig.Item(1, "aidx"));
        }
        AssertRow();
        await rig.Show(Camera);
        AssertRow();
    }

    // Basic controls is the fifth panel: a toolbar that lists it (first, as the sim's row does) gives
    // a row of five in PanelIds order, Basic controls last with its own key and reserved idx.
    [Fact]
    public async Task A_toolbar_listing_five_panels_gives_a_row_of_five_in_PanelIds_order()
    {
        using var rig = new Rig();
        rig.Toolbar.Panels.Insert(0, ("PANEL_CONTROLS", new FakePanel { Name = "Basic controls", PageId = 15 }));
        await rig.Step();
        Assert.Equal("6", rig.Last["count"]);
        Assert.Equal(new[] { "Weather", "Camera", "Communication", "Custom Toolbar", "Basic controls" },
            Enumerable.Range(0, 5).Select(i => rig.Item(i, "text")).ToArray());
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal("panel:" + CoherentSimToolbarClient.PanelIds[i], rig.Item(i, "key"));
            Assert.Equal((CoherentSimToolbarClient.PanelButtonIdxBase + 1 + i).ToString(CultureInfo.InvariantCulture), rig.Item(i, "aidx"));
        }
        Assert.Equal("panel:PANEL_CONTROLS", rig.Item(4, "key"));
        Assert.Equal((CoherentSimToolbarClient.PanelButtonIdxBase + 5).ToString(CultureInfo.InvariantCulture), rig.Item(4, "aidx"));
        Assert.Equal("tab", rig.Item(4, "kind"));
    }

    // Weather's time field is an Enter-only box with its own hint: both reach the window behind the row buttons.
    [Fact]
    public async Task An_enter_only_item_keeps_its_commit_and_hint_behind_the_row_buttons()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Weather);
        await rig.Step();
        rig.Link.PushRaw(new Dictionary<string, string>
        {
            ["count"] = "1",
            ["page"] = Weather,
            ["items.0.aidx"] = "3",
            ["items.0.text"] = "Local time, hours and minutes",
            ["items.0.type"] = "text",
            ["items.0.value"] = "03:04",
            ["items.0.commit"] = "enter",
            ["items.0.commitHint"] = "Press Enter to set it.",
        });
        await rig.Step();

        Assert.Equal("5", rig.Last["count"]);
        Assert.Equal("Local time, hours and minutes", rig.Item(4, "text"));
        Assert.Equal("enter", rig.Item(4, "commit"));
        Assert.Equal("Press Enter to set it.", rig.Item(4, "commitHint"));
        Assert.Equal("panel:" + Weather, rig.Item(0, "key"));
    }

    [Fact]
    public async Task Choosing_another_panel_closes_the_first()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Weather);
        var first = rig.Link;

        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(new[] { Weather, Weather, Camera }, rig.Toolbar.Toggles);
        Assert.True(first.Disposed);
        int disposed = rig.Events.IndexOf("dispose:11");
        int secondWeatherToggle = rig.Events.LastIndexOf("toggle:" + Weather);
        Assert.True(disposed >= 0 && disposed < secondWeatherToggle);
        Assert.Equal("Invisible", rig.Toolbar[Weather].State);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(2, rig.Links.Count);
        Assert.False(rig.Link.Disposed);
    }

    [Fact]
    public async Task Choosing_the_shown_panel_does_nothing()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);

        rig.Click(Camera);
        await rig.Step();
        await rig.Step();

        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Links);
        Assert.False(rig.Link.Disposed);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_panel_found_open_reads_open_is_shown_without_a_toggle_and_closed_on_leaving()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].State = "Detached";
        await rig.Step();
        Assert.Equal("Camera (open)", rig.Item(1, "text"));

        await rig.Show(Camera);
        Assert.Empty(rig.Toolbar.Toggles);
        Assert.Equal(Camera, rig.Client.ShownPanelId);

        rig.Client.SetActive(false);
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.True(rig.Link.Disposed);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task Leaving_a_panel_the_sim_already_closed_sends_no_toggle()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);

        rig.Toolbar[Camera].State = "Invisible";
        rig.Client.SetActive(false);
        await rig.Step();

        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task A_panel_that_never_appears_is_reported_and_closed_again()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal(new SimToolbarTimings().OpenAttempts, rig.Toolbar.Finds.Count);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Empty(rig.Links);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));

        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task A_panel_closed_in_the_sim_is_announced_once()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);

        rig.Toolbar[Camera].State = "Invisible";
        await rig.Step();
        await rig.Step();

        Assert.Equal(new[] { "Camera panel closed." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);

        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Links);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
    }

    [Fact]
    public async Task Hiding_the_window_closes_the_shown_panel()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);

        rig.Client.SetActive(false);
        await rig.Step();

        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        Assert.True(rig.Link.Disposed);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Empty(rig.Notices);

        // Shown again: nothing is wanted any more, so nothing reopens.
        rig.Client.SetActive(true);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
    }

    [Fact]
    public async Task Hidden_while_opening_closes_the_panel_that_appears()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.OnDelay = () => rig.Client.SetActive(false);
        rig.Click(Camera);
        await rig.Step();

        Assert.Null(rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        Assert.Empty(rig.Notices);
        Assert.Empty(rig.Links);
    }

    [Fact]
    public async Task A_second_choice_during_an_opening_wins()
    {
        using var rig = new Rig();
        rig.Toolbar[Weather].PageAppears = false;
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Click(Camera); };
        rig.Click(Weather);

        for (int i = 0; i < 5 && rig.Client.ShownPanelId != Camera; i++) await rig.Step();

        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal("Invisible", rig.Toolbar[Weather].State);
        Assert.Equal(new[] { Weather, Weather, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task Panel_commands_go_to_the_link_and_row_presses_do_not()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);

        // Index 2 is the reader's second item, which the window shows.
        var set = new Dictionary<string, string> { ["index"] = "2", ["value"] = "12.5" };
        rig.Click(2);
        rig.Client.EnqueueCommand("set_element_value", set);
        rig.Click(Rig.Aidx(Camera));

        Assert.Equal(2, rig.Link.Commands.Count);
        Assert.Equal("click_display_element", rig.Link.Commands[0].Command);
        Assert.Equal("2", rig.Link.Commands[0].Payload!["index"]);
        Assert.Equal("set_element_value", rig.Link.Commands[1].Command);
        Assert.Same(set, rig.Link.Commands[1].Payload);
    }

    [Fact]
    public async Task Get_display_elements_pushes_again_and_reaches_the_link()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        int pushes = rig.Pushes.Count;

        await rig.Step();
        Assert.Equal(pushes, rig.Pushes.Count);

        rig.Client.EnqueueCommand("get_display_elements");
        await rig.Step();
        Assert.Equal(pushes + 1, rig.Pushes.Count);
        Assert.Equal("get_display_elements", rig.Link.Commands.Single().Command);
    }

    [Fact]
    public async Task A_reader_on_the_wrong_page_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();

        rig.Link.Push("PANEL_ATC", "Frequency");
        await rig.Step();

        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
    }

    [Fact]
    public async Task A_link_the_sim_keeps_refusing_counts_as_not_opened()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();

        rig.Link.SimKeepsRefusing = true;
        await rig.Step();

        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task A_link_that_never_fills_counts_as_not_opened()
    {
        var timings = new SimToolbarTimings(FirstPushMs: 500);
        using var rig = new Rig(timings);
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();          // found: the link is made, and has not pushed
        rig.Now += timings.FirstPushMs - 1;
        // The wait is by the clock: steps do not use it up (every wake runs one: F5, the window's own refresh).
        for (int i = 0; i < 20; i++) await rig.Step();
        Assert.Empty(rig.Notices);
        Assert.False(rig.Link.Disposed);

        rig.Now += 1;              // FirstPushMs after the link was made
        await rig.Step();

        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task The_toolbar_going_away_after_content_shows_the_waiting_line()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Toolbar.Reachable = false;
        await rig.Step();
        await rig.Step();
        int before = rig.Pushes.Count;
        await rig.Step();

        Assert.Equal(before + 1, rig.Pushes.Count);
        Assert.Equal("1", rig.Last["count"]);
        Assert.Equal("Panels", rig.Last["page"]);
        Assert.Equal("Waiting for the simulator's toolbar.", rig.Item(0, "text"));
        Assert.Equal("static", rig.Item(0, "kind"));
        Assert.False(rig.Client.IsBridgeConnected);

        // Back: the row returns.
        rig.Toolbar.Reachable = true;
        await rig.Step();
        Assert.True(rig.Client.IsBridgeConnected);
        Assert.Equal("Weather", rig.Item(0, "text"));
        Assert.Equal(1, rig.ConnectedPushes);
    }

    [Fact]
    public async Task The_toolbar_never_reached_pushes_nothing()
    {
        using var rig = new Rig();
        rig.Toolbar.Reachable = false;
        await rig.Step();
        await rig.Step();
        await rig.Step();
        await rig.Step();

        Assert.Empty(rig.Pushes);
        Assert.Equal(0, rig.ConnectedPushes);
        Assert.False(rig.Client.IsBridgeConnected);
    }

    [Fact]
    public async Task The_toolbar_going_away_with_a_panel_shown_says_it_closed()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.Reachable = false;
        await rig.Step();
        await rig.Step();
        Assert.Empty(rig.Notices);
        await rig.Step();

        Assert.Equal(new[] { "Camera panel closed." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Waiting for the simulator's toolbar.", rig.Item(0, "text"));

        // Back: the panel still reads open, so it is closed (TBAR-5: it was this window's panel); it
        // is never shown again.
        rig.Toolbar.Reachable = true;
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Links);
        Assert.Single(rig.Notices);
    }

    [Fact]
    public async Task Dispose_closes_the_shown_panel_and_is_bounded()
    {
        var rig = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        await rig.Step();
        await rig.Show(Camera);
        rig.Client.Dispose();
        Assert.Equal(Camera, rig.Toolbar.Toggles[^1]);
        Assert.Equal(2, rig.Toolbar.Toggles.Count);
        Assert.True(rig.Link.Disposed);

        var hung = new Rig(new SimToolbarTimings(ExitCloseMs: ExitHungMs));
        await hung.Step();
        await hung.Show(Camera);
        hung.Toolbar.Hang = new TaskCompletionSource();
        var watch = Stopwatch.StartNew();
        hung.Client.Dispose();
        watch.Stop();
        Assert.True(watch.ElapsedMilliseconds < ExitHungMs + ExitSlackMs, $"Dispose took {watch.ElapsedMilliseconds} ms");
        Assert.True(hung.Link.Disposed);
        hung.Toolbar.Hang.TrySetResult();
    }

    [Fact]
    public async Task Names_are_the_sims_own_whatever_the_language()
    {
        using var rig = new Rig();
        rig.Toolbar[Weather].Name = "Wetter";
        rig.Toolbar[Camera].Name = "Kamera";
        await rig.Step();
        Assert.Equal("Wetter", rig.Item(0, "text"));
        Assert.Equal("Kamera", rig.Item(1, "text"));

        await rig.Show(Camera);
        Assert.Contains("Kamera", rig.Toolbar.Finds);
        Assert.Equal("Kamera (current page)", rig.Item(1, "text"));

        rig.Toolbar[Camera].State = "Invisible";
        await rig.Step();
        Assert.Equal(new[] { "Kamera panel closed." }, rig.Notices);
    }

    [Fact]
    public async Task A_missing_button_is_missing_from_the_row()
    {
        using var rig = new Rig();
        rig.Toolbar.Panels.RemoveAll(p => p.Id == Atc);
        await rig.Step();

        Assert.Equal("4", rig.Last["count"]);
        Assert.Equal("Weather", rig.Item(0, "text"));
        Assert.Equal("980001", rig.Item(0, "aidx"));
        Assert.Equal("Camera", rig.Item(1, "text"));
        Assert.Equal("980002", rig.Item(1, "aidx"));
        Assert.Equal("Custom Toolbar", rig.Item(2, "text"));
        Assert.Equal("980004", rig.Item(2, "aidx"));
        Assert.Equal("panel:PANEL_SETTINGS", rig.Item(2, "key"));
        Assert.Equal("Choose a panel.", rig.Item(3, "text"));
    }

    [Fact]
    public async Task Number_fields_pass_through_untouched_under_de_DE()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            using var rig = new Rig();
            await rig.Step();
            rig.Click(Camera);
            await rig.Step();
            rig.Link.PushRaw(new Dictionary<string, string>
            {
                ["count"] = "1",
                ["page"] = Camera,
                ["items.0.aidx"] = "3",
                ["items.0.text"] = "Zoom",
                ["items.0.type"] = "range",
                ["items.0.value"] = "12.5",
                ["items.0.min"] = "0.5",
                ["items.0.max"] = "38.7",
                ["items.0.step"] = "0.1",
                ["items.0.somethingNew"] = "x",
            });
            await rig.Step();

            Assert.Equal("5", rig.Last["count"]);
            Assert.Equal("3", rig.Item(4, "aidx"));
            Assert.Equal("Zoom", rig.Item(4, "text"));
            Assert.Equal("range", rig.Item(4, "type"));
            Assert.Equal("12.5", rig.Item(4, "value"));
            Assert.Equal("0.5", rig.Item(4, "min"));
            Assert.Equal("38.7", rig.Item(4, "max"));
            Assert.Equal("0.1", rig.Item(4, "step"));
            Assert.Equal("x", rig.Item(4, "somethingNew"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public async Task The_held_page_is_named_from_the_moment_the_link_exists()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        Assert.Equal(12, rig.Link.PageId);
        int lists = rig.Toolbar.ListHelds.Count;
        int toggles = rig.Toolbar.ToggleHelds.Count;

        // No push yet; another panel is chosen, so the next step lists, then closes Camera.
        rig.Click(Weather);
        await rig.Step();

        Assert.Equal(12, rig.Toolbar.ListHelds[lists]);
        Assert.Equal(Camera, rig.Toolbar.Toggles[toggles]);
        Assert.Equal(12, rig.Toolbar.ToggleHelds[toggles]);
        Assert.True(rig.Links[0].Disposed);
    }

    [Fact]
    public async Task The_close_check_lists_once_more_while_hidden_then_stops()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Client.SetActive(false);
        await rig.Step();                       // leaves: one toggle, a pending check
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        int lists = rig.Toolbar.ListHelds.Count;

        await rig.Step();                       // the check reads Camera closed
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);

        await rig.Step();                       // nothing pending: no call at all
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);
        Assert.Equal(2, rig.Toolbar.Toggles.Count);
    }

    // The give-up comes on the first list that answers at or after the deadline, and a hidden client
    // still reads that one list (TBAR-13).
    [Fact]
    public async Task A_panel_that_stays_open_after_its_closing_toggle_is_reported_once()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar[Camera].IgnoresToggles = true;   // the sim takes the press but the panel stays open
        rig.Client.SetActive(false);
        await rig.Step();                            // the one closing toggle
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        int lists = rig.Toolbar.ListHelds.Count;

        await rig.Step();                            // before the deadline: listed, still open, kept
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);
        Assert.Empty(rig.Notices);

        rig.Now += new SimToolbarTimings().CloseCheckMs + 1;
        await rig.Step();                            // past it, still hidden: listed once more, given up, said once
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);
        Assert.Equal(new[] { "Camera panel did not close." }, rig.Notices);
        await rig.Step();                            // settled: no call
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);

        rig.Client.SetActive(true);
        await rig.Step();
        Assert.Equal("Camera (open)", rig.Item(1, "text"));
        await rig.Step();
        await rig.Step();
        Assert.Single(rig.Notices);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    // ---- A panel being opened is closed on every way out -------------------------------------

    [Fact]
    public async Task Disposing_while_a_panel_opens_closes_it()
    {
        using var rig = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.Dispose(); };
        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        Assert.Empty(rig.Links);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task A_step_that_fails_mid_opening_still_closes_the_panel()
    {
        using var rig = new Rig();
        rig.Toolbar.FindThrows = 1;
        await rig.Step();
        rig.Click(Camera);
        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Step());
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        await rig.Step();

        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Empty(rig.Links);
        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));

        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    /// <summary>Chooses Camera and hides the window while it opens, before its state turned.</summary>
    private static async Task HideWhileOpening(Rig rig)
    {
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.SetActive(false); };
        rig.Click(Camera);
        await rig.Step();
    }

    [Fact]
    public async Task A_panel_hidden_before_its_state_turned_is_closed_when_it_reads_open()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 2;
        await HideWhileOpening(rig);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);   // it read closed: no closing toggle
        int lists = rig.Toolbar.ListHelds.Count;

        await rig.Step();                                     // it reads open: the one closing toggle
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        await rig.Step();                                     // still turning: the close check lists
        await rig.Step();                                     // reads closed: settled
        Assert.Equal(lists + 3, rig.Toolbar.ListHelds.Count);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);

        await rig.Step();                                     // nothing pending: no call
        Assert.Equal(lists + 3, rig.Toolbar.ListHelds.Count);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_panel_that_never_opened_is_never_toggled_again()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 1000;
        await HideWhileOpening(rig);
        int lists = rig.Toolbar.ListHelds.Count;

        await rig.Step();                                     // reads closed, before the deadline: kept
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);

        rig.Now += new SimToolbarTimings().CloseCheckMs + 1;
        await rig.Step();                                     // past it, still hidden: one more list, closed: cleared
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);

        await rig.Step();
        await rig.Step();
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count); // nothing owned: no call
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task Choosing_the_panel_again_takes_over_a_pending_close()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 3;
        await HideWhileOpening(rig);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        rig.Client.SetActive(true);
        rig.Click(Camera);
        // It still reads closed on this step's list (the lag is not used up): inside the window it
        // counts as toggled already, so no second opening toggle; its state turns while its page is looked for.
        rig.OnDelay = () =>
        {
            rig.OnDelay = null;
            Assert.Equal("Invisible", rig.Toolbar[Camera].State);
            rig.Toolbar[Camera].State = "Detached";
            rig.Toolbar[Camera].TurningTo = null;
        };
        await rig.Step();

        Assert.Null(rig.OnDelay);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        rig.Link.Push(Camera, "Zoom");
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Zoom", rig.Item(4, "text"));
        Assert.Empty(rig.Notices);
    }

    // ---- One owner list; Dispose lets a leave finish -------------------------------------------

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds > 5000) Assert.Fail("Timed out waiting for " + what);
            await Task.Delay(2);
        }
    }

    private static Task Reached(Gate gate) => gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(5));

    /// <summary>A rig on the real loop: waits yield 1 ms, the reader never times out, exit bound 600 ms
    /// unless the test passes its own.</summary>
    private static Rig LoopRig(int exitCloseMs = 600) =>
        new(new SimToolbarTimings(FirstPushMs: int.MaxValue, ExitCloseMs: exitCloseMs), loopDelay: true);

    private static async Task ShowOnLoop(Rig rig, string id)
    {
        rig.Client.Start();
        rig.Click(id);
        await WaitFor(() => rig.Client.ShownPanelId == id, id + " shown");
    }

    [Fact]
    public async Task Disposing_during_a_leave_still_closes_the_panel()
    {
        using var rig = LoopRig(ExitEndsByItselfMs);
        await ShowOnLoop(rig, Camera);
        rig.Toolbar.HoldListWhen = () => rig.Links[0].Disposed;   // the leave's list
        rig.Client.SetActive(false);
        await Reached(rig.Toolbar.ListGate);

        var watch = Stopwatch.StartNew();
        var dispose = Task.Run(rig.Client.Dispose);
        await Task.Delay(50);
        rig.Toolbar.ListGate.Release();
        await dispose;

        // It ended by itself: before the exit bound ran out.
        Assert.True(watch.ElapsedMilliseconds < ExitEndsByItselfMs, $"Dispose took {watch.ElapsedMilliseconds} ms");
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.True(rig.Link.Disposed);
    }

    // A closing toggle already on its way gets the whole of ExitCloseMs: canceling it earlier could
    // drop a press the sim then never sees, or leave one whose answer nobody reads.
    [Fact]
    public async Task Dispose_does_not_cancel_a_closing_toggle_in_flight()
    {
        // Real time: the release comes past half of the bound and 2.8 s inside it, room for a busy runner.
        const int exitCloseMs = 6000;
        using var rig = new Rig(new SimToolbarTimings(FirstPushMs: int.MaxValue, ExitCloseMs: exitCloseMs), loopDelay: true);
        await ShowOnLoop(rig, Camera);
        rig.Toolbar.HoldToggleWhen = () => rig.Links[0].Disposed; // the leave's closing toggle
        rig.Client.SetActive(false);
        await Reached(rig.Toolbar.ToggleGate);

        var watch = Stopwatch.StartNew();
        var dispose = Task.Run(rig.Client.Dispose);
        await Task.Delay(3200);                                  // past half of ExitCloseMs, well inside it
        rig.Toolbar.ToggleGate.Release();
        await dispose;

        Assert.True(watch.ElapsedMilliseconds < exitCloseMs + ExitSlackMs, $"Dispose took {watch.ElapsedMilliseconds} ms");
        Assert.Equal(0, rig.Toolbar.CanceledCalls);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
    }

    [Fact]
    public async Task A_leave_on_an_unreadable_list_closes_the_panel_once_the_list_answers()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.Reachable = false;
        rig.Client.SetActive(false);
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);

        rig.Toolbar.Reachable = true;
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    // A false answer may be a press that was delivered: never repeated inside CloseCheckMs, once after it (TBAR-13).
    [Fact]
    public async Task A_closing_toggle_that_was_not_delivered_is_repeated_once_after_the_deadline()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.TogglesRefused = 2;                          // neither press reaches the panel
        rig.Client.SetActive(false);
        await rig.Step();                                        // the closing toggle: answers false
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        await rig.Step();                                        // reads open, inside CloseCheckMs: no toggle
        rig.Now += closeCheckMs - 1;
        rig.Client.SetActive(true);
        await rig.Step();
        Assert.Equal(2, rig.Toolbar.Toggles.Count);

        rig.Now += 1;                                            // CloseCheckMs after its start
        await rig.Step();                                        // the one repeat, on an open reading
        Assert.Equal(new[] { Camera, Camera, Camera }, rig.Toolbar.Toggles);
        await rig.Step();
        Assert.Equal(3, rig.Toolbar.Toggles.Count);
        Assert.Empty(rig.Notices);

        rig.Now += closeCheckMs;                                 // still open after the repeat
        await rig.Step();
        Assert.Equal(new[] { "Camera panel did not close." }, rig.Notices);
        await rig.Step();
        await rig.Step();
        Assert.Single(rig.Notices);
        Assert.Equal(3, rig.Toolbar.Toggles.Count);
    }

    [Fact]
    public async Task A_closing_toggle_whose_answer_was_lost_is_not_sent_twice()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar[Camera].Lag = 2;                             // the press lands; the state turns on the 2nd list
        rig.Toolbar.TogglesLost = 1;                             // ... but its answer is lost: false
        rig.Client.SetActive(false);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        await rig.Step();                                        // still reads open: no second toggle
        Assert.Equal(2, rig.Toolbar.Toggles.Count);
        await rig.Step();                                        // reads closed: cleared
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        int lists = rig.Toolbar.ListHelds.Count;
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // nothing owned: no call
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task The_toolbar_coming_back_closes_the_panel_it_took_away()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.Reachable = false;
        await rig.Step();
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { "Camera panel closed." }, rig.Notices);

        rig.Toolbar.Reachable = true;                            // Camera still open
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Notices);
        Assert.Null(rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task The_toolbar_going_away_forgets_a_panel_not_yet_shown()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        rig.Toolbar.Reachable = false;
        await rig.Step();
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);

        rig.Toolbar.Reachable = true;
        await rig.Step();
        await rig.Step();
        Assert.Empty(rig.Toolbar.Toggles);
        Assert.Single(rig.Notices);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
    }

    [Fact]
    public async Task A_pending_opening_is_not_cleared_while_the_toolbar_is_away()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 1000;
        await HideWhileOpening(rig);                             // left reading closed, its opening not yet read open
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        rig.Toolbar.Reachable = false;
        await rig.Step();                                        // polled, unreadable
        rig.Now += new SimToolbarTimings().CloseCheckMs + 1;
        await rig.Step();                                        // past the deadline: polled again, still unreadable

        rig.Toolbar[Camera].State = "Detached";                  // the opening landed meanwhile
        rig.Toolbar[Camera].TurningTo = null;
        rig.Toolbar.Reachable = true;
        rig.Client.SetActive(true);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task An_inactive_client_stops_polling_CloseCheckMs_past_the_deadline_and_keeps_the_entry()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.Reachable = false;
        rig.Client.SetActive(false);
        await rig.Step();                                        // the leave: unreadable
        int lists = rig.Toolbar.ListHelds.Count;
        await rig.Step();                                        // inside the deadline: polled
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);

        rig.Now += closeCheckMs + 1;
        await rig.Step();                                        // past it with no list answered yet: still polled
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);

        rig.Now += closeCheckMs;
        await rig.Step();
        await rig.Step();
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);   // CloseCheckMs past it: no polling

        rig.Toolbar.Reachable = true;
        rig.Client.SetActive(true);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task A_retry_after_a_swallowed_opening_toggles_again()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 1000;                             // a toggle answers true; the panel never opens
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        rig.Now += new SimToolbarTimings().CloseCheckMs + 1;
        rig.Click(Camera);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task A_shown_panel_that_reads_closed_right_after_opening_is_not_dropped_at_once()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        Assert.Equal(Camera, rig.Client.ShownPanelId);

        rig.Toolbar[Camera].State = "Invisible";                 // the toolbar has not turned yet
        await rig.Step();
        Assert.Empty(rig.Notices);
        Assert.False(rig.Link.Disposed);
        Assert.Equal(Camera, rig.Client.ShownPanelId);

        rig.Now += new SimToolbarTimings().CloseCheckMs;
        await rig.Step();
        Assert.Equal(new[] { "Camera panel closed." }, rig.Notices);
        Assert.True(rig.Link.Disposed);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task Choosing_a_panel_that_is_still_closing_waits_for_it()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.StateLag = 2;                                // the closing toggle turns on the 2nd list
        rig.Client.SetActive(false);
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        rig.Toolbar.StateLag = 0;

        rig.Client.SetActive(true);
        rig.Click(Camera);
        await rig.Step();                                        // still reads open: waits
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Equal("Opening Camera…", rig.Item(4, "text"));
        Assert.Equal("Camera", rig.Item(1, "text"));
        Assert.Single(rig.Links);

        await rig.Step();                                        // reads closed: settled, then opened
        Assert.Equal(new[] { Camera, Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(2, rig.Links.Count);
        Assert.DoesNotContain(rig.Pushes, p => p["items.1.text"] == "Camera (open)");
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task Nothing_is_raised_or_toggled_after_Dispose_began()
    {
        using var rig = LoopRig();
        await ShowOnLoop(rig, Camera);
        await WaitFor(() => rig.Pushes.Count > 0, "a push");
        // The toolbar goes away; the list that would be the third failure is in flight when Dispose begins.
        rig.Toolbar.HoldListWhen = () => Volatile.Read(ref rig.Toolbar.UnreachableAnswers) >= 2;
        rig.Toolbar.Reachable = false;
        await Reached(rig.Toolbar.ListGate);
        int pushes = rig.Pushes.Count;

        rig.Client.Dispose();                                    // the held list is canceled: answers null

        Assert.Empty(rig.Notices);                               // not "Camera panel closed."
        Assert.Equal(pushes, rig.Pushes.Count);                  // not the waiting line
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);     // the toolbar never answered again

        await Task.Delay(100);                                   // the exit routine's last round has ended
        int lists = rig.Toolbar.ListCount;
        rig.Toolbar.Reachable = true;
        rig.Client.SetActive(true);
        rig.Click(Weather);
        await rig.Client.StepAsync();
        await Task.Delay(50);
        Assert.Equal(lists, rig.Toolbar.ListCount);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
        Assert.Equal(pushes, rig.Pushes.Count);
    }

    // ---- A taken-over panel stays owned; a lost toggle answer is never pressed twice ---------------

    /// <summary>Camera shown, then left on an unreadable list: a CloseWhenOpen entry for a panel that had read open.</summary>
    private static async Task LeaveOnUnreadableList(Rig rig)
    {
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.Reachable = false;
        rig.Client.SetActive(false);
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task Taking_over_a_pending_close_on_an_unanswered_list_keeps_the_panel_owned()
    {
        // Ending in a hide.
        using var rig = new Rig();
        await LeaveOnUnreadableList(rig);
        rig.Client.SetActive(true);
        rig.Click(Camera);
        await rig.Step();                                        // the take-over step: no list answer
        rig.Client.SetActive(false);
        await rig.Step();                                        // hidden: the entry is ordinary again
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        rig.Toolbar.Reachable = true;
        await rig.Step();                                        // a list answers, Camera open
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        // Ending in Dispose.
        var exiting = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        await LeaveOnUnreadableList(exiting);
        exiting.Client.SetActive(true);
        exiting.Click(Camera);
        await exiting.Step();
        exiting.Toolbar.Reachable = true;
        exiting.Client.Dispose();
        Assert.Equal(new[] { Camera, Camera }, exiting.Toolbar.Toggles);
    }

    [Fact]
    public async Task Disposing_during_the_page_search_of_a_taken_over_panel_closes_it()
    {
        using var rig = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        await LeaveOnUnreadableList(rig);
        rig.Toolbar.Reachable = true;
        rig.Toolbar[Camera].PageAppears = false;                 // its page is being looked for
        rig.Client.SetActive(true);
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.Dispose(); };
        rig.Click(Camera);
        await rig.Step();                                        // reads open: no opening toggle; Dispose mid-search

        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
    }

    [Fact]
    public async Task The_panel_being_opened_is_not_closed_by_its_own_pending_entry()
    {
        using var rig = new Rig();
        await LeaveOnUnreadableList(rig);
        rig.Toolbar.Reachable = true;
        rig.Client.SetActive(true);
        rig.Click(Camera);
        await rig.Step();                                        // reads open: shown, no closing toggle

        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        rig.Link.Push(Camera, "Zoom");
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        rig.Client.SetActive(false);                             // its own leave: exactly one closing toggle
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task Nothing_is_sent_once_Dispose_returned()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].IgnoresToggles = true;               // the opening toggle has not turned (however many lists)
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.Dispose(); };
        rig.Click(Camera);
        await rig.Step();                                        // Dispose mid-opening: the exit polls until time is up
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        rig.Toolbar[Camera].State = "Detached";                  // the opening lands after Dispose returned
        rig.Toolbar[Camera].TurningTo = null;
        await Task.Delay(100);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task An_entry_for_a_panel_no_longer_listed_is_cleared()
    {
        using var rig = new Rig();
        await LeaveOnUnreadableList(rig);
        rig.Toolbar.Panels.RemoveAll(p => p.Id == Camera);
        rig.Toolbar.Reachable = true;
        await rig.Step();                                        // an answered list without Camera: cleared
        int lists = rig.Toolbar.ListHelds.Count;
        await rig.Step();
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // nothing owned: no call
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task A_panel_that_finished_closing_during_the_leave_is_not_searched_for()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar[Camera].Lag = 2;                             // Camera's closing turns on the 2nd list
        rig.Click(Weather);
        await rig.Step();                                        // Camera left (closing), Weather shown
        Assert.Equal(Weather, rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera, Camera, Weather }, rig.Toolbar.Toggles);

        rig.Click(Camera);                                       // back to Camera inside the lag
        await rig.Step();                                        // Weather's leave reads Camera closed: step ends
        Assert.Empty(rig.Notices);
        Assert.Equal(new[] { Camera, Camera, Weather, Weather }, rig.Toolbar.Toggles);
        Assert.Equal("Opening Camera…", rig.Item(4, "text"));

        rig.Toolbar[Camera].Lag = 0;
        await rig.Step();                                        // a fresh list: one opening toggle
        Assert.Equal(new[] { Camera, Camera, Weather, Weather, Camera }, rig.Toolbar.Toggles);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_failed_opening_is_spoken_when_the_window_was_hidden_and_shown_again_meanwhile()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.SetActive(false); rig.Client.SetActive(true); };
        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task The_real_loop_steps_until_Dispose()
    {
        var rig = LoopRig(ExitEndsByItselfMs);
        rig.Client.Start();
        await WaitFor(() => rig.Toolbar.ListCount >= 3, "three steps");
        await WaitFor(() => rig.Pushes.Count > 0, "a push");
        rig.Click(Camera);                                       // wakes the loop's wait
        await WaitFor(() => rig.Client.ShownPanelId == Camera, "Camera shown");

        var watch = Stopwatch.StartNew();
        rig.Client.Dispose();
        // It ended by itself: before the exit bound ran out.
        Assert.True(watch.ElapsedMilliseconds < ExitEndsByItselfMs, $"Dispose took {watch.ElapsedMilliseconds} ms");
        await Task.Delay(100);                                   // the exit routine's last round has ended
        int lists = rig.Toolbar.ListCount;
        await Task.Delay(50);
        Assert.Equal(lists, rig.Toolbar.ListCount);             // the loop has ended
        Assert.Equal(1, rig.ConnectedPushes);
        Assert.Equal("Choose a panel.", rig.Pushes[0]["items.4.text"]);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    // ---- An opening toggle that answered false may still have been delivered ----------------------

    [Fact]
    public async Task An_opening_toggle_whose_answer_was_lost_is_closed_by_Dispose_during_the_search()
    {
        using var rig = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        rig.Toolbar[Camera].PageAppears = false;
        rig.Toolbar.TogglesLost = 1;                             // delivered: Camera opens; its answer reads false
        await rig.Step();
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.Dispose(); };
        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
    }

    [Fact]
    public async Task An_opening_toggle_whose_answer_was_lost_is_closed_after_a_hide_when_it_reads_open()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 2;                                // the state turns on the 2nd list after a toggle
        rig.Toolbar.TogglesLost = 1;                             // the opening toggle: delivered, answered false
        await HideWhileOpening(rig);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);     // left reading closed: no closing toggle yet

        await rig.Step();                                        // it reads open: the one closing toggle
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        await rig.Step();
        await rig.Step();                                        // reads closed: settled
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        int lists = rig.Toolbar.ListHelds.Count;
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // nothing owned: no call
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task An_opening_toggle_that_was_not_delivered_is_never_followed_by_a_closing_toggle()
    {
        using var rig = new Rig();
        rig.Toolbar.TogglesRefused = 1;                          // the press never reaches the panel: false
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();                                        // its page never appears
        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        // Owned until its deadline, in case the press was delivered after all: a hidden client reads on for it.
        rig.Client.SetActive(false);
        int lists = rig.Toolbar.ListHelds.Count;
        await rig.Step();
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);

        rig.Now += new SimToolbarTimings().CloseCheckMs;
        await rig.Step();                                        // at the deadline, still closed: cleared
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);
        await rig.Step();
        await rig.Step();
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);    // nothing owned: no call
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Notices);
    }

    // ---- "Opening <name>…" shows while the panel's page is looked for -------------------------------

    [Fact]
    public async Task The_opening_line_shows_while_the_page_is_looked_for()
    {
        using var rig = new Rig();
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        Dictionary<string, string>? during = null;
        rig.OnDelay = () =>
        {
            rig.OnDelay = null;
            during = rig.Last;
            rig.Toolbar[Camera].PageAppears = true;
        };
        rig.Click(Camera);
        await rig.Step();

        Assert.NotNull(during);
        Assert.Equal("5", during!["count"]);
        Assert.Equal("Opening Camera…", during["items.4.text"]);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
    }

    [Fact]
    public async Task The_opening_line_replaces_the_left_panels_items_during_the_search()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Weather);
        Assert.Equal("6", rig.Last["count"]);
        rig.Toolbar[Camera].PageAppears = false;
        Dictionary<string, string>? during = null;
        rig.OnDelay = () =>
        {
            rig.OnDelay = null;
            during = rig.Last;
            rig.Toolbar[Camera].PageAppears = true;
        };
        rig.Click(Camera);
        await rig.Step();

        Assert.NotNull(during);
        Assert.Equal("5", during!["count"]);                     // the row and one line: none of Weather's items
        Assert.Equal("Weather", during["items.0.text"]);         // no " (current page)" any more
        Assert.Equal("Opening Camera…", during["items.4.text"]);
        Assert.DoesNotContain(during.Values, v => v == "first" || v == "second");
        Assert.Equal(Camera, rig.Client.ShownPanelId);
    }

    // ---- A page of an earlier opening, and a link whose page is gone --------------------------------

    [Fact]
    public async Task A_panel_opened_again_is_not_linked_to_its_old_page()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Weather);                                 // on page 11
        rig.Click(Camera);
        await rig.Step();                                        // Weather closed, Camera shown
        Assert.Equal(Camera, rig.Client.ShownPanelId);

        // Weather again at once: its old page is still listed, and the toggle gives it a new one (21).
        rig.Toolbar[Weather].StalePageId = 11;
        rig.Click(Weather);
        await rig.Step();

        Assert.Equal(Weather, rig.Client.ShownPanelId);
        Assert.Equal(21, rig.Link.PageId);
        Assert.Equal("Weather", rig.Toolbar.Finds[^1]);
        Assert.Equal(11, rig.Toolbar.FindIgnores[^1]);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_panel_found_open_is_searched_for_without_ignoring_its_last_page()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);                                  // on page 12
        rig.Toolbar[Camera].State = "Invisible";                 // closed in the sim ...
        await rig.Step();
        Assert.Equal(new[] { "Camera panel closed." }, rig.Notices);
        rig.Toolbar[Camera].State = "Detached";                  // ... and opened there again

        rig.Click(Camera);
        await rig.Step();                                        // reads open: no toggle, so its page may be the same

        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Null(rig.Toolbar.FindIgnores[^1]);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(12, rig.Link.PageId);
    }

    [Fact]
    public async Task A_link_that_stops_answering_is_linked_again_on_the_panels_new_page()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);                                  // on page 12
        var dead = rig.Link;
        dead.Connected = false;                                  // its page is gone; the panel still reads open
        rig.Toolbar[Camera].StalePageId = 12;
        rig.Toolbar[Camera].PageId = 22;
        await rig.Step();                                        // first seen not connected
        rig.Now += closeCheckMs - 1;
        await rig.Step();
        Assert.False(dead.Disposed);
        Assert.Single(rig.Links);
        int pushes = rig.Pushes.Count;

        rig.Now += 1;                                            // not connected for CloseCheckMs
        await rig.Step();

        Assert.True(dead.Disposed);
        Assert.Equal(2, rig.Links.Count);
        Assert.Equal(22, rig.Link.PageId);
        Assert.Equal(12, rig.Toolbar.FindIgnores[^1]);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);     // it read open: no toggle
        Assert.Empty(rig.Notices);
        Assert.Contains(rig.Pushes.Skip(pushes), p => p["count"] == "5" && p["items.4.text"] == "Opening Camera…");

        rig.Link.Push(Camera, "Zoom");
        await rig.Step();
        Assert.Equal("Zoom", rig.Item(4, "text"));
    }

    [Fact]
    public async Task A_link_that_stops_answering_with_no_new_page_counts_as_not_opened()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);                                  // on page 12
        rig.Link.Connected = false;
        rig.Toolbar[Camera].StalePageId = 12;                    // still listed, and the only page with the name
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.Now += new SimToolbarTimings().CloseCheckMs;
        await rig.Step();                                        // dead: looked for again, never found

        Assert.True(rig.Link.Disposed);
        Assert.Single(rig.Links);                                // never linked to page 12 again
        Assert.Equal(new[] { "Could not open the Camera panel." }, rig.Notices);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);   // one closing toggle, on an open reading
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
        Assert.Null(rig.Client.ShownPanelId);
        Assert.Equal(1 + new SimToolbarTimings().OpenAttempts, rig.Toolbar.FindIgnores.Count);
        Assert.All(rig.Toolbar.FindIgnores.Skip(1), ignored => Assert.Equal(12, ignored));

        await rig.Step();
        await rig.Step();
        Assert.Single(rig.Notices);
        Assert.Equal(2, rig.Toolbar.Toggles.Count);
        Assert.Equal("Choose a panel.", rig.Item(4, "text"));
    }

    [Fact]
    public async Task A_link_not_connected_for_less_than_CloseCheckMs_is_left_alone()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Link.Connected = false;
        await rig.Step();                                        // first seen not connected
        rig.Now += closeCheckMs - 1;
        await rig.Step();
        rig.Link.Connected = true;                               // it answers again
        await rig.Step();
        rig.Link.Connected = false;                              // a new drop counts from its own start
        rig.Now += closeCheckMs - 1;
        await rig.Step();
        rig.Now += closeCheckMs - 1;
        await rig.Step();

        Assert.False(rig.Link.Disposed);
        Assert.Single(rig.Links);
        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Empty(rig.Notices);
        Assert.Single(rig.Toolbar.Finds);
    }

    [Fact]
    public async Task Disposing_while_a_dead_links_panel_is_looked_for_again_closes_it()
    {
        using var rig = new Rig(new SimToolbarTimings(ExitCloseMs: ExitEndsByItselfMs));
        await rig.Step();
        await rig.Show(Camera);
        rig.Link.Connected = false;
        rig.Toolbar[Camera].PageAppears = false;
        await rig.Step();
        rig.Now += new SimToolbarTimings().CloseCheckMs;
        rig.OnDelay = () => { rig.OnDelay = null; rig.Client.Dispose(); };
        await rig.Step();                                        // dead; Dispose while its new page is looked for

        Assert.True(rig.Links[0].Disposed);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);
    }

    // ---- An alert is in one reader pass only: it must reach the window whatever the step's pace -----

    private static Dictionary<string, string> PushWithAlert(string page, string alertKey, string alertText, params string[] texts)
    {
        var data = new Dictionary<string, string>
        {
            ["count"] = (texts.Length + 1).ToString(CultureInfo.InvariantCulture),
            ["page"] = page,
            ["items.0.aidx"] = "0",
            ["items.0.text"] = alertText,
            ["items.0.kind"] = "alert",
            ["items.0.live"] = "assertive",
            ["items.0.key"] = alertKey,
        };
        for (int i = 0; i < texts.Length; i++)
        {
            data[$"items.{i + 1}.aidx"] = (i + 1).ToString(CultureInfo.InvariantCulture);
            data[$"items.{i + 1}.text"] = texts[i];
            data[$"items.{i + 1}.kind"] = "text";
        }
        return data;
    }

    [Fact]
    public async Task An_alert_in_a_push_replaced_before_the_step_sent_it_is_carried_into_the_next_payload()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        // The reader's pass with the alert, then, before any step ran, its next pass without it.
        rig.Link.PushRaw(PushWithAlert(Camera, "refused:1", "Zoom level: 5,000 not entered.", "first", "second"));
        rig.Link.Push(Camera, "first", "second");

        await rig.Step();

        Assert.Equal("7", rig.Last["count"]);                    // four row buttons, the alert, two items
        Assert.Equal("alert", rig.Item(4, "kind"));
        Assert.Equal("refused:1", rig.Item(4, "key"));
        Assert.Equal("Zoom level: 5,000 not entered.", rig.Item(4, "text"));
        Assert.Equal("assertive", rig.Item(4, "live"));
        Assert.Equal("first", rig.Item(5, "text"));
        Assert.Equal("1", rig.Item(5, "aidx"));
        Assert.Equal("second", rig.Item(6, "text"));

        // Sent once: the pass after a payload that held it carries nothing.
        rig.Link.Push(Camera, "first", "second");
        await rig.Step();
        Assert.Equal("6", rig.Last["count"]);
        Assert.Equal("first", rig.Item(4, "text"));
    }

    [Fact]
    public void Carrying_alerts_keeps_every_unsent_one_once()
    {
        var first = PushWithAlert(Camera, "refused:1", "one", "a");
        var second = PushWithAlert(Camera, "refused:2", "two", "a");
        var plain = new Dictionary<string, string> { ["count"] = "1", ["page"] = Camera, ["items.0.aidx"] = "1", ["items.0.text"] = "a", ["items.0.kind"] = "text" };

        // Nothing to carry: the newer push itself.
        Assert.Same(plain, CoherentSimToolbarClient.CarryUnsentAlerts(plain, plain));
        Assert.Same(first, CoherentSimToolbarClient.CarryUnsentAlerts(first, first));

        // Two unsent passes, each with an alert of its own, then a plain one: both alerts, oldest first.
        var merged = CoherentSimToolbarClient.CarryUnsentAlerts(CoherentSimToolbarClient.CarryUnsentAlerts(first, second), plain);
        Assert.Equal("3", merged["count"]);
        Assert.Equal(new[] { "one", "two", "a" }, new[] { merged["items.0.text"], merged["items.1.text"], merged["items.2.text"] });
        Assert.Equal(new[] { "refused:1", "refused:2" }, new[] { merged["items.0.key"], merged["items.1.key"] });
        Assert.Equal("1", merged["items.2.aidx"]);
        Assert.Equal(Camera, merged["page"]);
        Assert.Equal("1", plain["count"]);                       // a pushed payload is never changed
    }

    // ---- What debug.log says of a press, a set, the reader's answer and a closing press -----------------
    //
    // The in-sim run of 2026-12-17 could not tell from the log whether a typed time had reached the
    // panel, what the reader answered, or whether the panel was closed at exit.

    [Fact]
    public void A_forwarded_press_or_set_is_logged_with_its_item_and_its_value()
    {
        var value = new Dictionary<string, string> { ["index"] = "7", ["value"] = "15:30" };
        Assert.Equal("set_element_value forwarded: item 7 \"Local time, hours and minutes\" (text), value \"15:30\"",
            CoherentSimToolbarClient.ForwardedLine("set_element_value", "7", ("Local time, hours and minutes", "text", ""), value));
        // A press has no value, and a payload that carries one for it says nothing of it.
        Assert.Equal("click_display_element forwarded: item 2 \"Live (selected)\" (tab)",
            CoherentSimToolbarClient.ForwardedLine("click_display_element", "2", ("Live (selected)", "tab", ""), new Dictionary<string, string> { ["index"] = "2" }));
        Assert.Equal("click_display_element forwarded: item 2 \"Live\" (tab)",
            CoherentSimToolbarClient.ForwardedLine("click_display_element", "2", ("Live", "tab", ""), value));
        // A set with no value in its payload, or no payload: an empty value, never a throw.
        Assert.Equal("set_element_value forwarded: item 3 \"Zoom level\" (range), value \"\"",
            CoherentSimToolbarClient.ForwardedLine("set_element_value", "3", ("Zoom level", "range", ""), null));
        // A keyed item names its key: its text holds a value that changes.
        Assert.Equal("click_display_element forwarded: item 9 \"Month December, next\" (button, key step-next:Time/Month)",
            CoherentSimToolbarClient.ForwardedLine("click_display_element", "9", ("Month December, next", "button", "step-next:Time/Month"), null));
    }

    [Fact]
    public void The_sentences_a_reader_push_says_are_its_alert_items_texts()
    {
        Assert.Equal(new[] { "Time 3:30 PM" },
            CoherentSimToolbarClient.AlertTexts(PushWithAlert(Weather, "refused:4", "Time 3:30 PM", "first", "second")));
        var two = CoherentSimToolbarClient.CarryUnsentAlerts(PushWithAlert(Weather, "refused:1", "one", "a"), PushWithAlert(Weather, "refused:2", "two", "a"));
        Assert.Equal(new[] { "one", "two" }, CoherentSimToolbarClient.AlertTexts(two));
        // No alert, no count, a count that is no number: none.
        Assert.Empty(CoherentSimToolbarClient.AlertTexts(new Dictionary<string, string>
            { ["count"] = "1", ["items.0.aidx"] = "1", ["items.0.text"] = "a", ["items.0.kind"] = "text" }));
        Assert.Empty(CoherentSimToolbarClient.AlertTexts(new Dictionary<string, string>()));
        Assert.Empty(CoherentSimToolbarClient.AlertTexts(new Dictionary<string, string> { ["count"] = "x", ["items.0.kind"] = "alert", ["items.0.text"] = "a" }));
        // An alert item with no text says nothing.
        Assert.Empty(CoherentSimToolbarClient.AlertTexts(new Dictionary<string, string> { ["count"] = "1", ["items.0.kind"] = "alert" }));
    }

    [Fact]
    public void A_closing_press_is_logged_whatever_it_answered()
    {
        // At exit nothing reads the toolbar again, so no "Closed" line follows: this line is the record.
        Assert.Equal("Closing PANEL_CAMERA: the toolbar press answered true", CoherentSimToolbarClient.ClosingLine(Camera, answered: true));
        Assert.Equal("Closing PANEL_CAMERA: the toolbar press answered false (perhaps not delivered, perhaps its answer was lost)",
            CoherentSimToolbarClient.ClosingLine(Camera, answered: false));
    }

    // ---- A press reaches only the item the window showed ---------------------------------------------

    [Fact]
    public async Task A_press_on_an_item_that_changed_since_the_window_was_sent_it_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);                                  // the window holds "first" (1) and "second" (2)
        rig.Link.Push(Camera, "other", "second");                // the reader's item 1 is another now; not merged yet
        int pushes = rig.Pushes.Count;

        rig.Click(1);
        rig.Client.EnqueueCommand("set_element_value", new Dictionary<string, string> { ["index"] = "1", ["value"] = "5" });

        Assert.Empty(rig.Link.Commands);
        // Said, since the window has already said "Activating" for the press.
        Assert.Equal(new[] { CoherentSimToolbarClient.PressDroppedNotice, CoherentSimToolbarClient.SetDroppedNotice }, rig.Notices);
        await rig.Step();
        Assert.Equal(pushes + 1, rig.Pushes.Count);              // the window gets the reader's newest items
        Assert.Equal("other", rig.Item(4, "text"));

        // An index neither view holds: dropped, and the window is sent its items again though nothing changed.
        rig.Click(9);
        Assert.Empty(rig.Link.Commands);
        await rig.Step();
        Assert.Equal(pushes + 2, rig.Pushes.Count);
        Assert.Equal("other", rig.Item(4, "text"));
    }

    [Fact]
    public async Task A_press_on_an_item_whose_type_changed_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        Dictionary<string, string> Item(string type) => new()
        {
            ["count"] = "1",
            ["page"] = Camera,
            ["items.0.aidx"] = "3",
            ["items.0.text"] = "Zoom",
            ["items.0.type"] = type,
        };
        rig.Link.PushRaw(Item("range"));
        await rig.Step();
        rig.Link.PushRaw(Item("checkbox"));                      // the same text on another control; not merged yet

        rig.Click(3);

        Assert.Empty(rig.Link.Commands);
    }

    private static Dictionary<string, string> OneItem(string type, string text, string? key)
    {
        var d = new Dictionary<string, string>
        {
            ["count"] = "1",
            ["page"] = Camera,
            ["items.0.aidx"] = "3",
            ["items.0.text"] = text,
            ["items.0.type"] = type,
        };
        if (key != null) d["items.0.key"] = key;
        return d;
    }

    [Fact]
    public async Task A_second_press_on_a_keyed_button_whose_label_changed_reaches_the_link()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Month November, next", "step-next:Date/Month"));
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Month December, next", "step-next:Date/Month"));   // not merged yet

        rig.Click(3);

        var command = Assert.Single(rig.Link.Commands);
        Assert.Equal("click_display_element", command.Command);
        Assert.Equal("3", command.Payload!["index"]);
    }

    [Fact]
    public async Task A_press_on_an_item_whose_key_changed_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Next", "step-next:Date/Month"));
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Next", "step-next:Date/Day"));

        rig.Click(3);

        Assert.Empty(rig.Link.Commands);
    }

    [Fact]
    public async Task A_press_on_an_item_keyed_in_only_one_view_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Next", "step-next:Date/Month"));
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Next", null));        // keyed in the window's view only
        rig.Click(3);
        Assert.Empty(rig.Link.Commands);

        await rig.Step();                                        // the window now holds the unkeyed item
        rig.Link.PushRaw(OneItem("button", "Next", "step-next:Date/Month"));   // keyed in the newest push only
        rig.Click(3);
        Assert.Empty(rig.Link.Commands);
    }

    [Fact]
    public async Task A_press_on_a_keyed_item_whose_type_changed_is_dropped()
    {
        using var rig = new Rig();
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();
        rig.Link.PushRaw(OneItem("button", "Next", "step-next:Date/Month"));
        await rig.Step();
        rig.Link.PushRaw(OneItem("checkbox", "Next", "step-next:Date/Month"));

        rig.Click(3);

        Assert.Empty(rig.Link.Commands);
    }

    [Fact]
    public async Task A_press_on_an_unchanged_item_reaches_the_link_though_another_item_changed()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Link.Push(Camera, "first", "changed");               // item 2 changed; item 1 is what the window shows

        rig.Click(1);
        var set = new Dictionary<string, string> { ["index"] = "1", ["value"] = "5" };
        rig.Client.EnqueueCommand("set_element_value", set);

        Assert.Equal(2, rig.Link.Commands.Count);
        Assert.Equal("1", rig.Link.Commands[0].Payload!["index"]);
        Assert.Same(set, rig.Link.Commands[1].Payload);
    }

    [Fact]
    public async Task A_row_press_is_never_dropped_as_stale()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Link.Push(Camera, "other");                          // the reader's items changed; not merged yet

        rig.Click(Weather);
        await rig.Step();

        Assert.Equal(Weather, rig.Client.ShownPanelId);
        Assert.Empty(rig.Links[0].Commands);
    }

    [Fact]
    public async Task A_links_push_soon_after_a_list_is_merged_without_reading_the_toolbar_again()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        int lists = rig.Toolbar.ListHelds.Count;

        rig.Link.Push(Camera, "Zoom", "Drone", "Follow");
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // the last list is younger than ListIntervalMs
        Assert.Equal("7", rig.Last["count"]);
        Assert.Equal("Follow", rig.Item(6, "text"));

        rig.Now += new SimToolbarTimings().ListIntervalMs;       // an older list is read again first
        rig.Link.Push(Camera, "Zoom");
        await rig.Step();
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);
        Assert.Equal("Zoom", rig.Item(4, "text"));

        await rig.Step();                                        // a step with no new push reads the toolbar as before
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);
    }

    // ---- A hidden window still finishes a close --------------------------------------------------------

    [Fact]
    public async Task A_hidden_client_repeats_a_closing_toggle_that_was_not_delivered_once()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.TogglesRefused = 1;                          // the closing press never reaches the panel
        rig.Client.SetActive(false);
        await rig.Step();                                        // the closing toggle: answers false
        await rig.Step();                                        // reads open, inside CloseCheckMs: no toggle
        rig.Now += closeCheckMs - 1;
        await rig.Step();
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);

        rig.Now += 1;                                            // CloseCheckMs after its start, still hidden
        await rig.Step();                                        // the one repeat, on an open reading
        Assert.Equal(new[] { Camera, Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Invisible", rig.Toolbar[Camera].State);

        await rig.Step();                                        // reads closed: settled
        int lists = rig.Toolbar.ListHelds.Count;
        rig.Now += closeCheckMs;
        await rig.Step();
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // nothing owned: no call
        Assert.Equal(3, rig.Toolbar.Toggles.Count);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_hidden_client_says_once_that_a_panel_did_not_close()
    {
        int closeCheckMs = new SimToolbarTimings().CloseCheckMs;
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Toolbar.TogglesRefused = 2;                          // neither press reaches the panel
        rig.Client.SetActive(false);
        await rig.Step();                                        // the closing toggle: answers false
        rig.Now += closeCheckMs;
        await rig.Step();                                        // the one repeat
        Assert.Equal(new[] { Camera, Camera, Camera }, rig.Toolbar.Toggles);
        Assert.Empty(rig.Notices);

        rig.Now += closeCheckMs;
        await rig.Step();                                        // still open after the repeat: given up, said once
        Assert.Equal(new[] { "Camera panel did not close." }, rig.Notices);
        int lists = rig.Toolbar.ListHelds.Count;
        rig.Now += closeCheckMs;
        await rig.Step();
        await rig.Step();
        Assert.Equal(lists, rig.Toolbar.ListHelds.Count);        // settled: an inactive client calls nothing
        Assert.Single(rig.Notices);
        Assert.Equal(3, rig.Toolbar.Toggles.Count);
    }
}
