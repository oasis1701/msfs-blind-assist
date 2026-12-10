using System.Diagnostics;
using System.Globalization;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The panel lifecycle of <see cref="CoherentSimToolbarClient"/>, through a fake toolbar (four panels,
/// a toggle flips Invisible and Detached) and fake links (one per page a panel is found on). Every
/// step is driven by hand and every wait returns at once: nothing here reaches the debugger.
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
        public bool IsOpen => new SimPanelInfo("", Name, State).IsOpen;
        /// <summary>The state a toggle set that the toolbar does not show yet, and the lists left until it does.</summary>
        public string? TurningTo;
        public int ListsUntilTurn;
    }

    private sealed class FakeToolbar : ISimToolbar
    {
        public readonly List<(string Id, FakePanel Panel)> Panels = new();
        public readonly List<string> Toggles = new();
        public readonly List<int?> ListHelds = new();
        public readonly List<int?> ToggleHelds = new();
        public readonly List<string> Finds = new();
        private readonly List<string> _events;
        /// <summary>False: every list answers null (the toolbar page not reached).</summary>
        public bool Reachable = true;
        /// <summary>Set: every call waits on it, whatever its token says.</summary>
        public TaskCompletionSource? Hang;
        /// <summary>A toggled panel's state turns only on the StateLag-th list after the toggle (0: at once).</summary>
        public int StateLag;
        /// <summary>The next this many FindPanelPageAsync calls throw.</summary>
        public int FindThrows;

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

        public async Task<IReadOnlyList<SimPanelInfo>?> ListAsync(int? heldPageId, CancellationToken ct)
        {
            ListHelds.Add(heldPageId);
            if (Hang != null) await Hang.Task;
            if (!Reachable) return null;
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
            Toggles.Add(panelId);
            ToggleHelds.Add(heldPageId);
            _events.Add("toggle:" + panelId);
            var panel = this[panelId];
            bool open = panel.TurningTo != null ? panel.TurningTo != "Invisible" : panel.IsOpen;
            string next = open ? "Invisible" : "Detached";
            if (StateLag <= 0) { panel.State = next; panel.TurningTo = null; }
            else { panel.TurningTo = next; panel.ListsUntilTurn = StateLag; }
            return true;
        }

        public async Task<int?> FindPanelPageAsync(string shownName, CancellationToken ct)
        {
            if (Hang != null) await Hang.Task;
            if (FindThrows > 0) { FindThrows--; throw new InvalidOperationException("find failed"); }
            Finds.Add(shownName);
            foreach (var (_, panel) in Panels)
                if (panel.Name == shownName && panel.IsOpen && panel.PageAppears) return panel.PageId;
            return null;
        }
    }

    private sealed class FakeLink : ISimPanelLink
    {
        public readonly int PageId;
        private readonly List<string> _events;
        public bool Started;
        public bool Disposed;
        public readonly List<bool> ActiveCalls = new();
        public readonly List<(string Command, Dictionary<string, string>? Payload)> Commands = new();

        public FakeLink(int pageId, List<string> events) { PageId = pageId; _events = events; }

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;
        public bool IsBridgeConnected => Started && !Disposed;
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

        public Rig(SimToolbarTimings? timings = null)
        {
            Toolbar = new FakeToolbar(Events);
            Client = new CoherentSimToolbarClient(Toolbar,
                id => { var link = new FakeLink(id, Events); Links.Add(link); return link; },
                timings ?? new SimToolbarTimings(),
                (_, _) => { OnDelay?.Invoke(); return Task.CompletedTask; },
                () => Now);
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

        var set = new Dictionary<string, string> { ["index"] = "7", ["value"] = "12.5" };
        rig.Click(7);
        rig.Client.EnqueueCommand("set_element_value", set);
        rig.Click(Rig.Aidx(Camera));

        Assert.Equal(2, rig.Link.Commands.Count);
        Assert.Equal("click_display_element", rig.Link.Commands[0].Command);
        Assert.Equal("7", rig.Link.Commands[0].Payload!["index"]);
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
        var timings = new SimToolbarTimings(FirstPushSteps: 3);
        using var rig = new Rig(timings);
        await rig.Step();
        rig.Click(Camera);
        await rig.Step();          // found: the first step without a push
        await rig.Step();
        Assert.Empty(rig.Notices);
        Assert.False(rig.Link.Disposed);

        await rig.Step();          // the third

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

        // Back: the panel the pilot was told closed is not opened again.
        rig.Toolbar.Reachable = true;
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Single(rig.Links);
        Assert.Single(rig.Notices);
    }

    [Fact]
    public async Task Dispose_closes_the_shown_panel_and_is_bounded()
    {
        var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Client.Dispose();
        Assert.Equal(Camera, rig.Toolbar.Toggles[^1]);
        Assert.Equal(2, rig.Toolbar.Toggles.Count);
        Assert.True(rig.Link.Disposed);

        var hung = new Rig(new SimToolbarTimings(ExitCloseMs: 100));
        await hung.Step();
        await hung.Show(Camera);
        hung.Toolbar.Hang = new TaskCompletionSource();
        var watch = Stopwatch.StartNew();
        hung.Client.Dispose();
        watch.Stop();
        Assert.True(watch.ElapsedMilliseconds < 2000, $"Dispose took {watch.ElapsedMilliseconds} ms");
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

    [Fact]
    public async Task A_close_the_sim_ignores_is_given_up_at_its_deadline_without_a_second_toggle()
    {
        using var rig = new Rig();
        await rig.Step();
        await rig.Show(Camera);
        rig.Client.SetActive(false);
        await rig.Step();
        rig.Toolbar[Camera].State = "Detached";  // the sim did not close it
        int lists = rig.Toolbar.ListHelds.Count;

        await rig.Step();                        // still before the deadline: listed, kept
        Assert.Equal(lists + 1, rig.Toolbar.ListHelds.Count);

        rig.Now += new SimToolbarTimings().CloseCheckMs + 1;
        await rig.Step();                        // past it: listed, given up
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);

        await rig.Step();                        // cleared: no call
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);
        Assert.Equal(new[] { Camera, Camera }, rig.Toolbar.Toggles);
    }

    // ---- A panel being opened is closed on every way out -------------------------------------

    [Fact]
    public async Task Disposing_while_a_panel_opens_closes_it()
    {
        using var rig = new Rig();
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
        await rig.Step();                                     // past it: cleared
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);

        await rig.Step();
        await rig.Step();
        Assert.Equal(lists + 2, rig.Toolbar.ListHelds.Count);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
    }

    [Fact]
    public async Task Choosing_the_panel_again_takes_over_a_pending_close()
    {
        using var rig = new Rig();
        rig.Toolbar.StateLag = 2;
        await HideWhileOpening(rig);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);

        rig.Client.SetActive(true);
        rig.Click(Camera);
        await rig.Step();

        Assert.Equal(Camera, rig.Client.ShownPanelId);
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        rig.Link.Push(Camera, "Zoom");
        await rig.Step();
        await rig.Step();
        Assert.Equal(new[] { Camera }, rig.Toolbar.Toggles);
        Assert.Equal("Zoom", rig.Item(4, "text"));
        Assert.Empty(rig.Notices);
    }
}
