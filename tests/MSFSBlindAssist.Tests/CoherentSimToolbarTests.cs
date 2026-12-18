using System.Text.Json;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The one-shot calls to the sim's toolbar page, through a fake page list and a fake eval that
/// records every (page id, script) it is handed. Nothing here reaches the debugger.
/// </summary>
public class CoherentSimToolbarTests
{
    private const string PanelIdsCall =
        "__MSFSBA_SIM_TOOLBAR.list([\"PANEL_WEATHER_REWORKED\",\"PANEL_CAMERA\",\"PANEL_ATC\",\"PANEL_SETTINGS\",\"PANEL_CONTROLS\"])";

    private const string ListAnswer =
        "{\"ok\":true,\"panels\":[{\"id\":\"PANEL_WEATHER_REWORKED\",\"name\":\"Wetter\",\"state\":\"Detached\"},"
        + "{\"id\":\"PANEL_CAMERA\",\"name\":\"Kamera\",\"state\":\"Invisible\"}]}";

    /// <summary>A sim with Panel.html pages: each answers identify() with its panel ID.</summary>
    private sealed class FakeSim
    {
        public readonly List<(int Id, string Title, string PanelId)> Pages = new();
        public readonly List<(int PageId, string Js)> Evals = new();
        /// <summary>The answer to a list or toggle call; identify is answered from <see cref="Pages"/>.</summary>
        public Func<int, string, string> Answer = (_, _) => ListAnswer;
        /// <summary>When set, every eval waits for it before answering.</summary>
        public TaskCompletionSource? Gate;

        public string PageList() => JsonSerializer.Serialize(
            Pages.Select(p => new { id = p.Id, title = p.Title, url = "coui://html_UI/Global/Panel.html" }));

        public async Task<string> Eval(int pageId, string js, CancellationToken ct)
        {
            lock (Evals) Evals.Add((pageId, js));
            if (Gate != null) await Gate.Task;
            if (js.EndsWith(".identify()", StringComparison.Ordinal))
            {
                var page = Pages.FirstOrDefault(p => p.Id == pageId);
                return page.Title == null ? "" : JsonSerializer.Serialize(new { panelId = page.PanelId });
            }
            return Answer(pageId, js);
        }

        public int IdentifyCount => Evals.Count(e => e.Js.EndsWith(".identify()", StringComparison.Ordinal));

        public CoherentSimToolbar Toolbar() =>
            new(_ => Task.FromResult<string?>(PageList()), Eval, () => "/*script*/");
    }

    [Fact]
    public async Task The_toolbar_page_is_found_by_its_panel_ID_whatever_the_language()
    {
        var sim = new FakeSim();
        sim.Pages.Add((9, "Toolbar", "PANEL_CAMERA"));
        sim.Pages.Add((4, "Werkzeugleiste", CoherentSimToolbar.ToolbarPanelId));

        var panels = await sim.Toolbar().ListAsync(null, CancellationToken.None);

        Assert.NotNull(panels);
        var listCalls = sim.Evals.Where(e => e.Js.Contains(".list(")).ToList();
        Assert.Single(listCalls);
        Assert.Equal(4, listCalls[0].PageId);
    }

    [Fact]
    public async Task The_held_page_is_never_probed()
    {
        var sim = new FakeSim();
        sim.Pages.Add((9, "Kamera", "PANEL_CAMERA"));
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        var toolbar = sim.Toolbar();

        Assert.NotNull(await toolbar.ListAsync(heldPageId: 9, CancellationToken.None));
        sim.Answer = (_, _) => "{\"ok\":true,\"before\":\"Invisible\"}";
        Assert.True(await toolbar.ToggleAsync("PANEL_CAMERA", heldPageId: 9, CancellationToken.None));

        Assert.NotEmpty(sim.Evals);
        Assert.DoesNotContain(sim.Evals, e => e.PageId == 9);
    }

    [Fact]
    public async Task The_toolbar_page_id_is_kept_until_a_call_fails()
    {
        var sim = new FakeSim();
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        var toolbar = sim.Toolbar();

        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));
        // Page 9 comes first and is probed too, so the toolbar was found with two identify calls, once.
        int identifiesAfterTwoLists = sim.IdentifyCount;
        Assert.Equal(2, identifiesAfterTwoLists);

        // The toolbar page stops answering: the call fails and the id is dropped.
        sim.Answer = (_, _) => "";
        Assert.Null(await toolbar.ListAsync(null, CancellationToken.None));
        Assert.Equal(identifiesAfterTwoLists, sim.IdentifyCount);

        // The sim rebuilt its toolbar as page 15: the next call probes again and lists there.
        sim.Answer = (_, _) => ListAnswer;
        sim.Pages.RemoveAll(p => p.Id == 4);
        sim.Pages.Add((15, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));

        Assert.True(sim.IdentifyCount > identifiesAfterTwoLists);
        Assert.Equal(15, sim.Evals.Last().PageId);
        Assert.Contains(".list(", sim.Evals.Last().Js);
    }

    [Fact]
    public async Task A_toolbar_page_no_longer_listed_is_probed_for_again()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        var toolbar = sim.Toolbar();
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));

        sim.Pages.Clear();
        sim.Pages.Add((15, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));

        Assert.DoesNotContain(sim.Evals.Skip(2), e => e.PageId == 4);
        Assert.Equal(15, sim.Evals.Last().PageId);
    }

    [Fact]
    public async Task No_toolbar_page_is_null()
    {
        var sim = new FakeSim();
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));

        var toolbar = sim.Toolbar();
        Assert.Null(await toolbar.ListAsync(null, CancellationToken.None));
        Assert.False(await toolbar.ToggleAsync("PANEL_CAMERA", null, CancellationToken.None));
        Assert.DoesNotContain(sim.Evals, e => !e.Js.EndsWith(".identify()", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListAsync_asks_for_the_five_panels_as_one_array()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));

        await sim.Toolbar().ListAsync(null, CancellationToken.None);

        Assert.EndsWith(PanelIdsCall, sim.Evals.Last().Js);
    }

    [Fact]
    public void ParseList_reads_names_and_states()
    {
        const string json = "{\"ok\":true,\"panels\":["
            + "{\"id\":\"PANEL_WEATHER_REWORKED\",\"name\":\"Wetter\",\"state\":\"Detached\"},"
            + "{\"id\":\"PANEL_CAMERA\",\"name\":\"Camera\",\"state\":\"Invisible\"},"
            + "{\"id\":\"PANEL_ATC\",\"name\":\"Communication\",\"state\":\"Unset\"},"
            + "{\"id\":\"PANEL_SETTINGS\",\"name\":\"Custom Toolbar\",\"state\":\"\"},"
            + "{\"id\":\"PANEL_A\",\"name\":\"A\",\"state\":\"Extern\"},"
            + "{\"id\":\"PANEL_B\",\"name\":\"B\",\"state\":\"Collapsed\"}]}";

        var panels = CoherentSimToolbar.ParseList(json);

        Assert.NotNull(panels);
        Assert.Equal(6, panels.Count);
        Assert.Equal(new SimPanelInfo("PANEL_WEATHER_REWORKED", "Wetter", "Detached"), panels[0]);
        Assert.Equal(new[] { true, false, false, false, true, true }, panels.Select(p => p.IsOpen));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"ok\":false}")]
    [InlineData("[]")]
    public void ParseList_of_an_unreadable_answer_is_null(string json)
    {
        Assert.Null(CoherentSimToolbar.ParseList(json));
    }

    [Fact]
    public void A_call_writes_its_arguments_as_JSON_literals()
    {
        string call = CoherentSimToolbar.BuildCall("s", "toggle", "PANEL_CAMERA");

        Assert.StartsWith("s\n;", call);
        Assert.EndsWith("__MSFSBA_SIM_TOOLBAR.toggle(\"PANEL_CAMERA\")", call);
        Assert.EndsWith("__MSFSBA_SIM_TOOLBAR.identify()", CoherentSimToolbar.BuildCall("s", "identify"));
    }

    [Fact]
    public void A_string_array_argument_is_written_as_one_JSON_array()
    {
        string call = CoherentSimToolbar.BuildCall("s", "list",
            (object)new[] { "PANEL_WEATHER_REWORKED", "PANEL_CAMERA", "PANEL_ATC", "PANEL_SETTINGS", "PANEL_CONTROLS" });

        Assert.EndsWith(PanelIdsCall, call);
    }

    [Fact]
    public void A_quote_or_backslash_in_an_argument_cannot_break_out_of_the_call()
    {
        const string hostile = "A\"); evil(\"\\";
        const string prefix = "s\n;__MSFSBA_SIM_TOOLBAR.toggle(";

        string call = CoherentSimToolbar.BuildCall("s", "toggle", hostile);

        Assert.StartsWith(prefix, call);
        Assert.EndsWith(")", call);
        string literal = call.Substring(prefix.Length, call.Length - prefix.Length - 1);
        // The argument is one JSON string, the one handed in: nothing in it ends the literal early.
        Assert.Equal(hostile, JsonSerializer.Deserialize<string>(literal));
        Assert.DoesNotContain("\"); evil", call);
    }

    [Theory]
    [InlineData("{\"ok\":true,\"before\":\"Invisible\"}", true)]
    [InlineData("{\"ok\":false,\"why\":\"missing\"}", false)]
    [InlineData("", false)]
    [InlineData("not json", false)]
    public async Task ToggleAsync_is_true_only_for_an_ok_answer(string answer, bool expected)
    {
        var sim = new FakeSim { Answer = (_, _) => answer };
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));

        bool sent = await sim.Toolbar().ToggleAsync("PANEL_CAMERA", null, CancellationToken.None);

        Assert.Equal(expected, sent);
        Assert.EndsWith("__MSFSBA_SIM_TOOLBAR.toggle(\"PANEL_CAMERA\")", sim.Evals.Last().Js);
    }

    [Fact]
    public async Task FindPanelPage_takes_the_exact_title_and_never_the_toolbar_page()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));
        sim.Pages.Add((10, "Camera settings", "PANEL_OTHER"));
        var toolbar = sim.Toolbar();
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));
        int evalsBefore = sim.Evals.Count;

        Assert.Equal(9, await toolbar.FindPanelPageAsync("Camera", null, CancellationToken.None));
        Assert.Null(await toolbar.FindPanelPageAsync("Toolbar", null, CancellationToken.None));
        Assert.Null(await toolbar.FindPanelPageAsync("camera", null, CancellationToken.None));
        // Finding a page reads the page list only: no page is evaluated.
        Assert.Equal(evalsBefore, sim.Evals.Count);
    }

    [Fact]
    public async Task FindPanelPage_before_the_toolbar_is_known_finds_nothing()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));

        var toolbar = sim.Toolbar();
        Assert.Null(await toolbar.FindPanelPageAsync("Toolbar", null, CancellationToken.None));
        Assert.Empty(sim.Evals);
    }

    [Fact]
    public async Task FindPanelPage_of_two_pages_with_the_name_takes_the_newest()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        sim.Pages.Add((21, "Camera", "PANEL_CAMERA"));
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));
        var toolbar = sim.Toolbar();
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));

        Assert.Equal(21, await toolbar.FindPanelPageAsync("Camera", null, CancellationToken.None));
    }

    [Fact]
    public async Task FindPanelPage_never_answers_the_page_it_is_told_to_ignore()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        sim.Pages.Add((9, "Camera", "PANEL_CAMERA"));
        var toolbar = sim.Toolbar();
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));

        // The closed panel's page is still listed, and it is the only one with the name.
        Assert.Null(await toolbar.FindPanelPageAsync("Camera", ignorePageId: 9, CancellationToken.None));

        // The new page is listed too: it is taken, whichever of the two ids is the higher.
        sim.Pages.Add((7, "Camera", "PANEL_CAMERA"));
        Assert.Equal(7, await toolbar.FindPanelPageAsync("Camera", ignorePageId: 9, CancellationToken.None));
        Assert.Equal(9, await toolbar.FindPanelPageAsync("Camera", ignorePageId: 7, CancellationToken.None));
        Assert.Equal(9, await toolbar.FindPanelPageAsync("Camera", null, CancellationToken.None));
    }

    [Fact]
    public async Task Two_calls_never_run_at_the_same_time()
    {
        var sim = new FakeSim();
        sim.Pages.Add((4, "Toolbar", CoherentSimToolbar.ToolbarPanelId));
        var toolbar = sim.Toolbar();
        Assert.NotNull(await toolbar.ListAsync(null, CancellationToken.None));   // the toolbar id is known now
        int before = sim.Evals.Count;

        sim.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var list = toolbar.ListAsync(null, CancellationToken.None);
        Assert.Equal(before + 1, sim.Evals.Count);   // the list call is pending in the page

        sim.Answer = (_, js) => js.Contains(".toggle(") ? "{\"ok\":true,\"before\":\"Invisible\"}" : ListAnswer;
        var toggle = toolbar.ToggleAsync("PANEL_CAMERA", null, CancellationToken.None);
        await Task.Delay(100);
        Assert.Equal(before + 1, sim.Evals.Count);   // the toggle evaluates nothing yet
        Assert.False(toggle.IsCompleted);

        sim.Gate.SetResult();
        Assert.NotNull(await list);
        Assert.True(await toggle);
        Assert.Equal(before + 2, sim.Evals.Count);
        Assert.Contains(".toggle(", sim.Evals.Last().Js);
    }
}
