using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 26 Task 4: the ND and every function of it in one window, on Alt+N (the owner, 2026-11-13: "the whole point is to
/// have the nd plus all its functions in one place"): the ND and its airport map, its mode and range, every EFIS button that changes
/// it, BTV; the list first, as the Fenix's ND window. Ctrl+Shift+B no longer opens it.</summary>
public class A350NdWindowEfisTests
{
    /// <summary>The ND's and the PFD's own captures in a whole inner unit capture (plan v2-04 Task 5: the window reads the ND's own
    /// capture, the autobrake from the side's PFD).</summary>
    private static A350DrawCapture Nd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    private static A350DrawCapture? GroundPfd(int side) => A350Fixtures.OwnOf(side == 0 ? "v2_pfd_cpt_ground.json" : "v2_pfd_fo_ground.json", "PFD");

    [Fact]
    public void Its_efis_keys_are_the_sides_nd_buttons()
    {
        Assert.Equal(new[] { "CSTR", "WPT", "VORD", "NDB", "ARPT", "VOR 1", "WX", "TERR", "TRAF", "VOR 2", "TAXI" },
            A350NdWindow.EfisKeys.Select(k => k.Label));
        Assert.Equal(new[]
        {
            "A350_EFIS_TSK_1_LEFT", "A350_EFIS_TSK_2_LEFT", "A350_EFIS_TSK_3_LEFT", "A350_EFIS_TSK_4_LEFT", "A350_EFIS_TSK_5_LEFT",
            "A350_EFIS_BSK_1_LEFT", "A350_EFIS_BSK_2_LEFT", "A350_EFIS_BSK_3_LEFT", "A350_EFIS_BSK_4_LEFT", "A350_EFIS_BSK_5_LEFT",
            "A350_EFIS_TAXI_LEFT",
        }, A350NdWindow.EfisKeys.Select(k => k.Row(0)));
        Assert.All(A350NdWindow.EfisKeys, k => Assert.EndsWith("_RIGHT", k.Row(1)));
        Assert.Equal(new[] { "TAXI" }, A350NdWindow.EfisKeys.Where(k => k.Toggle).Select(k => k.Label));
    }

    // Every row of each EFIS panel is on the PFD window or the ND window: nothing the panel does is left out of the two.
    [Theory]
    [InlineData("EFIS Captain", 0)]
    [InlineData("EFIS First Officer", 1)]
    public void Every_efis_row_is_on_the_pfd_or_the_nd_window(string panel, int side)
    {
        var onWindows = A350PfdWindow.Keys.Select(k => k.Row(side)).Append(A350PfdWindow.QnhRow(side))
            .Concat(A350NdWindow.EfisKeys.Select(k => k.Row(side)))
            .Append(A350NdWindow.KnobRow(side, mode: true)).Append(A350NdWindow.KnobRow(side, mode: false)).ToHashSet();
        var rows = A350PanelLayout.Place(A350ControlMap.Load()).RowsByPanel[panel].Select(r => r.Key).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Contains(row, onWindows));
    }

    [Fact]
    public void Every_row_it_presses_is_a_row_of_the_aircraft()
    {
        var rows = new IniBuildsA350Definition().GetVariables();
        foreach (int side in new[] { 0, 1 })
            Assert.All(A350NdWindow.EfisKeys, k => Assert.True(rows.ContainsKey(k.Row(side)), k.Row(side)));
    }

    [Fact]
    public void Alt_n_opens_it_and_ctrl_shift_b_no_longer_does()
    {
        Assert.Equal("ND", A350Hotkeys.DisplayWindows[HotkeyAction.ReadDisplayND]);
        Assert.DoesNotContain(HotkeyAction.ShowOANS, A350Hotkeys.DisplayWindows.Keys);
    }

    private sealed class Rows : IA350WindowRows
    {
        public readonly List<string> Log = new();
        public string? State(string row) => row == "A350_EFIS_TSK_1_LEFT" ? "On" : null;
        public void Press(string row, double value = 1) => Log.Add($"press {row}");
        public void Toggle(string row) => Log.Add($"toggle {row}");
        public void Type(string row, string text) => Log.Add($"type {row} {text}");
    }

    private static A350NdWindow Window(IA350WindowRows rows) => new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false,
        new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, rows);

    // Plan v2-04 Task 6 follow-up: an ND that cannot take an action says why, not that the debugger may be down.
    [Fact]
    public async Task The_nd_window_says_why_a_dark_or_moved_nd_cannot_be_clicked()
    {
        var speech = new SpeechCapture();
        static A350NdInput InputFor(A350ScreenReading? reading) => new(_ => { }, (_, _) => Task.CompletedTask,
            screen => Task.FromResult<A350ScreenReading?>(reading is null ? null : reading with { Screen = screen }),
            _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(null),
            (_, _, _, _) => Task.FromResult(""), (_, _, _, _, _, _) => Task.FromResult(""));
        A350NdWindow Build(A350NdInput input) => new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false,
            input, speech, (_, _, _) => { }, (_, _) => null, null, new Rows());
        var dark = new A350ScreenReading(A350Screen.CaptainNd, null, A350UnitState.Off, true, null);
        var nowhere = new A350ScreenReading(A350Screen.CaptainNd, null, A350UnitState.On, false, A350ScreenReading.NotShown);
        var unread = (A350ScreenReading?)null;
        // Windows are built before the first await.
        using var darkWindow = Build(InputFor(dark));
        using var nowhereWindow = Build(InputFor(nowhere));
        using var unreadWindow = Build(InputFor(unread));
        const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic;
        static async Task Drag(A350NdWindow w) => await (Task)typeof(A350NdWindow).GetMethod("DragAsync", all)!.Invoke(w, new object[] { 1f, 1f })!;
        static async Task Activate(A350NdWindow w)
        {
            typeof(A350NdWindow).GetField("_lines", all)!.SetValue(w, new[] { new MfdLine("button", "STD", 10, 20) });
            var list = w.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();
            list.SetLines(new[] { "STD" });
            list.SelectedIndex = 0;
            await (Task)typeof(A350NdWindow).GetMethod("ActivateAsync", all)!.Invoke(w, null)!;
        }

        await Drag(darkWindow);
        await Activate(darkWindow);
        await Drag(nowhereWindow);
        await Activate(nowhereWindow);
        await Drag(unreadWindow);
        await Activate(unreadWindow);
        Assert.Equal(new[]
        {
            IniBuildsA350Definition.DarkScreen, IniBuildsA350Definition.DarkScreen,
            A350ScreenReading.NotShown, A350ScreenReading.NotShown,
            A350NdWindow.CannotBeReached, A350NdWindow.CannotBeReached,
        }, speech.Interrupts);
    }

    // The Fenix's order: the list first, then the controls, the side box last.
    [Fact]
    public void The_list_comes_first_then_the_controls()
    {
        using var form = Window(new Rows());
        var order = form.Controls.Cast<Control>().OrderBy(c => c.TabIndex).Select(c => c.AccessibleName).ToList();
        Assert.Equal(new[] { "ND display", "Text: type, then Enter on a field", "ND mode", "ND range", "EFIS", "BTV controls", "Side" }, order);
    }

    // The owner, 2026-12-22: "arm runway should come after the controls to read and arm runway exits, given that the runway chosen
    // in the MFD is already selected by default and arming a runway is only needed when switching to another one", in the tab
    // order and in position. Before (the owner, 2026-11-25, F2) the runway's box and button came first.
    [Fact]
    public void The_landing_runway_comes_after_the_exits_controls()
    {
        using var form = Window(new Rows());
        var btv = form.Controls.Cast<Control>().Single(c => c.AccessibleName == "BTV controls");
        string Name(Control c) => c.AccessibleName ?? c.Text;
        var byTab = btv.Controls.Cast<Control>().OrderBy(c => c.TabIndex).Select(Name).ToList();
        var byPosition = btv.Controls.Cast<Control>().Select(Name).ToList();   // a flow panel lays its controls out in this order
        var expected = new[] { "Read exits", "BTV exit", "Arm exit", "Landing runway", "Arm runway", "Clear BTV", "BTV" };
        Assert.Equal(expected, byTab);
        Assert.Equal(expected, byPosition);
        Assert.Equal(Enumerable.Range(0, expected.Length), btv.Controls.Cast<Control>().OrderBy(c => c.TabIndex).Select(c => c.TabIndex));
    }

    private static ComboBox RunwayBox(A350NdWindow form) =>
        form.Controls.Cast<Control>().Single(c => c.AccessibleName == "BTV controls").Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Landing runway");

    private static readonly A350ArrivalRunways Tjsj = new("TJSJ", new[] { "08", "10", "26", "28" }, "10");

    /// <summary>The window on a zoomed Plan ND that draws <paramref name="nd"/>, with the aircraft's own runways and exits as given.</summary>
    private static A350NdWindow WithRunways(A350ArrivalRunways? runways, A350LandingExits? exits = null, A350DrawCapture? nd = null,
        SpeechCapture? speech = null) =>
        new(_ => nd, _ => Task.FromResult(nd), _ => false, new A350NdInput(_ => { }), speech ?? new SpeechCapture(), (_, _, _) => { },
            (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows(),
            aircraftExits: () => Task.FromResult(exits), aircraftRunways: () => Task.FromResult(runways))
        {
            Wait = _ => Task.CompletedTask,
        };

    private static Task ReadExits(A350NdWindow form) =>
        (Task)typeof(A350NdWindow).GetMethod("ReadExitsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, new object[] { 0 })!;

    // The owner, 2026-12-22 ("Yes, fill it"): the box was empty when the window opened. It holds every runway of the flight plan's
    // arrival airport as the aircraft's own airport map has them, the landing runway selected, with no press and the ND not moved.
    [Fact]
    public async Task The_landing_runway_box_holds_the_arrival_airports_runways_once_the_window_is_open()
    {
        using var form = WithRunways(Tjsj);
        await form.FillRunwaysAsync();
        Assert.Equal(new[] { "08", "10", "26", "28" }, RunwayBox(form).Items.Cast<string>());
        Assert.Equal("10", RunwayBox(form).SelectedItem);
    }

    // No runway is the landing runway yet (none chosen in the MFD's arrival): the box selects none, never the list's first.
    [Fact]
    public async Task With_no_landing_runway_the_box_selects_none()
    {
        using var form = WithRunways(Tjsj with { Landing = null });
        await form.FillRunwaysAsync();
        Assert.Equal(4, RunwayBox(form).Items.Count);
        Assert.Equal(-1, RunwayBox(form).SelectedIndex);
    }

    [Fact]
    public async Task With_no_runways_from_the_aircraft_the_box_stays_empty_until_the_exits_are_read()
    {
        using var form = WithRunways(null);
        await form.FillRunwaysAsync();
        Assert.Empty(RunwayBox(form).Items);
    }

    // Arm runway said nothing with no runway chosen (OMDB, 2026-12-27: the box was empty, the arrival's map not loaded).
    [Theory]
    [InlineData(true, "Choose a landing runway, then Arm runway.")]
    [InlineData(false, "No landing runway is listed yet. With an arrival in the flight plan, press Read exits.")]
    public async Task Arm_runway_with_none_chosen_says_what_to_do(bool listed, string expected)
    {
        var speech = new SpeechCapture();
        using var form = WithRunways(listed ? Tjsj with { Landing = null } : null, speech: speech);
        await form.FillRunwaysAsync();
        await form.ArmRunwayAsync();
        Assert.Equal(new[] { expected }, speech.All);
    }

    // "Press Read exits" would be the wrong answer while that is what the ND is busy with.
    [Fact]
    public async Task Arm_runway_while_the_exits_are_read_says_that_the_nd_is_busy()
    {
        var speech = new SpeechCapture();
        using var form = WithRunways(null, speech: speech);
        typeof(A350NdWindow).GetField("_arming", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(form, true);
        await form.ArmRunwayAsync();
        Assert.Equal(new[] { A350NdWindow.StillBusy }, speech.All);
    }

    // The owner, 2026-12-21: after Read exits the box "only shows the runway that is actually selected as the landing runway, so
    // switching to another runway isn't actually possible". With the aircraft's own exits read the map is never
    // looked at, and the box took its runways from the map alone.
    [Fact]
    public async Task Read_exits_leaves_every_runway_of_the_airport_in_the_box()
    {
        var exits = new A350LandingExits("TJSJ", "10", new[] { new A350ExitLine("H4", 998, 0, 30, true, true) });
        using var form = WithRunways(Tjsj, exits);
        await ReadExits(form);
        Assert.Equal(new[] { "08", "10", "26", "28" }, RunwayBox(form).Items.Cast<string>());
        Assert.Equal("10", RunwayBox(form).SelectedItem);
    }

    // Where the aircraft holds no runways (no arrival airport in the flight plan, or its map not loaded), the box takes
    // the runways the zoomed map names, as before.
    [Fact]
    public async Task Without_the_aircrafts_runways_read_exits_fills_the_box_from_the_map()
    {
        var map = Nd("v2_nd_cpt_plan_zoom_airport");
        var onMap = A350NdPage.Read(map, A350BtvArming.PlanMode, A350BtvArming.ZoomRange)
            .Select(l => System.Text.RegularExpressions.Regex.Match(l.Spoken, @"^Runway (\d{2}[LCR]?)\b")).Where(m => m.Success)
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(onMap);
        using var form = WithRunways(null, nd: map);
        await ReadExits(form);
        Assert.Equal(onMap.OrderBy(r => r, StringComparer.Ordinal), RunwayBox(form).Items.Cast<string>().OrderBy(r => r, StringComparer.Ordinal));
    }

    private static MfdLine RunwayOnMap(A350DrawCapture map, string runway) =>
        A350NdPage.Read(map, A350BtvArming.PlanMode, A350BtvArming.ZoomRange)
            .First(l => l.Kind == "map" && l.Spoken.StartsWith($"Runway {runway}", StringComparison.Ordinal));

    // The list is the arrival airport's; on the ground the ND in Plan shows the departure's map. A runway chosen from the list is
    // never clicked on the map of another airport, where a runway of the same name would become the landing runway.
    [Fact]
    public async Task A_runway_of_the_arrival_airport_is_never_clicked_on_another_airports_map()
    {
        var map = Nd("v2_nd_cpt_plan_zoom_map_menu_not_in_fpln");   // TJSJ's map (2026-12-22)
        Assert.Contains(A350NdPage.Read(map, A350BtvArming.PlanMode, A350BtvArming.ZoomRange), l => A350BtvArming.MapShows(l.Spoken, "TJSJ"));
        var name = RunwayOnMap(map, "10");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(map, () => map, clicks);
        Assert.Equal(A350BtvArming.OtherAirportSentence("10", "KMIA"), await Step(form, 0, new A350BtvArming.SetLandingRunway("10", "KMIA")));
        Assert.DoesNotContain((name.ClickX, name.ClickY), clicks);
    }

    [Fact]
    public async Task A_runway_of_the_airport_the_map_shows_is_clicked_by_its_name()
    {
        var map = Nd("v2_nd_cpt_plan_zoom_map_menu_not_in_fpln");
        var name = RunwayOnMap(map, "10");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(map, () => map, clicks);
        Assert.Equal("SET LDG RWY is not available: is the airport in the flight plan?", await Step(form, 0, new A350BtvArming.SetLandingRunway("10", "TJSJ")));
        Assert.Contains((name.ClickX, name.ClickY), clicks);
    }

    [Fact]
    public void An_efis_button_reads_its_state_and_presses_its_row()
    {
        var rows = new Rows();
        using var form = Window(rows);
        form.RefreshEfisStates();
        var cstr = form.EfisButtons[0];
        Assert.Equal("CSTR: On", cstr.Text);
        Assert.Equal("WPT", form.EfisButtons[1].Text);
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cstr, new object[] { EventArgs.Empty });
        Assert.Equal(new[] { "press A350_EFIS_TSK_1_LEFT" }, rows.Log);
    }

    private sealed class StateRows : IA350WindowRows
    {
        public string? Cstr;
        public string? State(string row) => row == "A350_EFIS_TSK_1_LEFT" ? Cstr : null;
        public void Press(string row, double value = 1) { }
        public void Toggle(string row) { }
        public void Type(string row, string text) { }
    }

    // Final review 2a, the ND window too: a tick on the draw from before a press returned before the EFIS buttons' labels.
    [Fact]
    public async Task A_tick_on_the_older_draw_still_refreshes_the_efis_buttons()
    {
        var older = Nd("v2_nd_cpt_arc_anf_1");
        var fresh = Nd("v2_nd_cpt_arc_anf_1");
        var rows = new StateRows();
        using var form = new A350NdWindow(_ => older, _ => Task.FromResult<A350DrawCapture?>(fresh), _ => false,
            new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, rows);
        await form.RefreshAsync(true);
        rows.Cstr = "On";
        await form.RefreshAsync(false);   // the monitor's latest is still the draw from before
        Assert.Equal("CSTR: On", form.EfisButtons[0].Text);
    }

    // OTHH, 2026-12-24: 34L picked from the open Map item list left the pilot on "ARPT SEL tab", the row number 34L had had.
    [Fact]
    public async Task A_pick_from_the_map_item_list_puts_the_pilot_on_its_field()
    {
        var nd = Nd("v2_nd_mapdata_rwy_list");
        using var form = new A350NdWindow(_ => nd, _ => Task.FromResult<A350DrawCapture?>(nd), _ => false,
            new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, new StateRows());
        await form.RefreshAsync(true);
        var list = form.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();
        list.SelectedIndex = Array.IndexOf(Items(form), "34L");
        nd = Nd("v2_nd_mapdata_34l");
        await form.RefreshAsync(true);
        Assert.Equal("Map item: 34L, cyan", Items(form)[list.SelectedIndex]);
    }

    // Plan 26's review minor: the ND window differed from the other five (its list named "ND", its title, no taskbar entry).
    [Fact]
    public void It_is_named_and_shown_as_the_other_display_windows()
    {
        using var form = Window(new Rows());
        Assert.Equal("A350 ND", form.Text);
        Assert.True(form.ShowInTaskbar);
        Assert.Equal("ND display", form.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single().AccessibleName);
    }

    private static string[] Items(Form form) => form.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single().Items.Cast<string>().ToArray();

    // Re-review I1: a side switched while the fresh draw was on its way read the captain's draw as the first officer's ND, and Enter
    // then clicked the first officer's ND at the captain's places. A draw is its own side's.
    [Fact]
    public async Task A_draw_for_one_side_is_never_shown_for_the_other()
    {
        var captainsDraw = Nd("v2_nd_cpt_arc_anf_1");
        var firstOfficersLatest = Nd("v2_nd_fo_arc_20");
        var draw = new TaskCompletionSource<A350DrawCapture?>();
        using var form = new A350NdWindow(side => side == 0 ? captainsDraw : firstOfficersLatest, _ => draw.Task, _ => false,
            new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, new Rows());
        var refresh = form.RefreshAsync(true);
        form.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Side").SelectedIndex = 1;
        draw.SetResult(captainsDraw);
        await refresh;
        Assert.Equal(A350NdWindow.PageLines(firstOfficersLatest, false).Shown, Items(form));
    }

    // Re-review M10: presses close together read one fresh draw, after the last, as the display windows do.
    [Fact]
    public async Task Presses_close_together_read_one_fresh_draw()
    {
        var latest = Nd("v2_nd_cpt_arc_anf_1");
        int drawn = 0;
        var wait = new TaskCompletionSource();
        using var form = new A350NdWindow(_ => latest, _ => { drawn++; return Task.FromResult<A350DrawCapture?>(Nd("v2_nd_cpt_arc_anf_1")); },
            _ => false, new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, new Rows())
        { Wait = _ => wait.Task };
        var presses = Enumerable.Range(0, 5).Select(_ => form.AfterActionAsync()).ToList();
        wait.SetResult();
        await Task.WhenAll(presses);
        Assert.Equal(1, drawn);
    }

    // The owner, 2026-12-20 (check 25): the window says "Selected track" while the FCU is in TRK/FPA, asked at each read, as the
    // definition gives it (L:INI_TRACK_FPA_STATE); "Selected heading" otherwise.
    [Fact]
    public async Task The_selected_mark_follows_the_fcus_trk_fpa()
    {
        var nd = Nd("v2_pfd_cpt_flight_hdg_mode");
        bool track = true;
        using var form = new A350NdWindow(_ => nd, _ => Task.FromResult<A350DrawCapture?>(nd), _ => false, new A350NdInput(_ => { }),
            new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, new Rows(), trackSelected: () => track)
        { Wait = _ => Task.CompletedTask };
        var list = form.Controls.OfType<ListBox>().Single(c => c.AccessibleName == "ND display");
        await form.RefreshAsync(false);
        Assert.Contains("Selected track: 284, cyan", list.Items.Cast<object>().Select(i => i.ToString()));
        track = false;
        await form.RefreshAsync(false);
        Assert.Contains("Selected heading: 284, cyan", list.Items.Cast<object>().Select(i => i.ToString()));
    }

    // Re-review M10: a fresh read asked for while one runs is a fresh read after it, never a plain one the older draw then blocks.
    [Fact]
    public async Task A_fresh_read_asked_while_one_runs_follows_it_fresh()
    {
        var latest = Nd("v2_nd_cpt_arc_anf_1");
        int drawn = 0;
        var first = new TaskCompletionSource<A350DrawCapture?>();
        using var form = new A350NdWindow(_ => latest, _ => ++drawn == 1 ? first.Task : Task.FromResult<A350DrawCapture?>(Nd("v2_nd_cpt_arc_anf_1")),
            _ => false, new A350NdInput(_ => { }), new SpeechCapture(), (_, _, _) => { }, (_, _) => null, null, new Rows());
        var running = form.RefreshAsync(true);
        _ = form.RefreshAsync(true);   // asked while the first runs
        first.SetResult(Nd("v2_nd_cpt_arc_anf_1"));
        await running;
        for (int i = 0; i < 20 && drawn < 2; i++) await Task.Yield();
        Assert.Equal(2, drawn);
    }

    private static Task Run(A350NdWindow form, string method) =>
        (Task)typeof(A350NdWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null)!;

    // Re-review M2: a BTV sequence works on the side it started on. A side switched while it runs (Clear BTV takes seconds) never has
    // its knobs turned: before, the steps after the switch took the first officer's ND and turned its knobs to the zoom.
    [Fact]
    public async Task A_btv_sequence_keeps_the_side_it_started_on()
    {
        var stand = Nd("v2_nd_cpt_arc_20");   // no airport map: the LANDING tab never opens, the ND is put back
        var knobs = new List<int>();
        A350NdWindow? form = null;
        form = new A350NdWindow(_ => stand,
            _ =>
            {
                form!.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Side").SelectedIndex = 1;
                return Task.FromResult<A350DrawCapture?>(stand);
            },
            _ => false, A350NdInputTests.Input(_ => { }), new SpeechCapture(),
            (side, _, _) => knobs.Add(side), (_, _) => 3, null, new Rows(), pfdLatest: GroundPfd) { Wait = _ => Task.CompletedTask };
        try
        {
            await Run(form, "ClearBtvAsync");
            Assert.NotEmpty(knobs);
            Assert.All(knobs, side => Assert.Equal(0, side));
        }
        finally { form.Dispose(); }
    }

    // Review m2: a draw that fails says nothing of what the ND shows. A step looking without waiting tries again rather than take a line
    // for gone: with the functions panel open, one failed draw made Clear BTV click the Functions button (closing the panel) first.
    // The LANDING tab as 2.0.0 draws it with no landing runway (TJSJ, 2026-12-22, the airport not in the F-PLN).
    [Fact]
    public async Task A_failed_draw_is_never_taken_for_a_line_gone()
    {
        var landing = Nd("v2_nd_cpt_plan_zoom_landing_tab_none");
        var torn = landing with { Error = "torn" };
        int draws = 0;
        var clicks = new List<(float X, float Y)>();
        using var form = new A350NdWindow(_ => landing, _ => Task.FromResult<A350DrawCapture?>(++draws == 2 ? torn : landing), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))),
            new SpeechCapture(), (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows(), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await Run(form, "ClearBtvAsync");
        var field = A350NdPage.Read(landing, A350BtvArming.PlanMode, A350BtvArming.ZoomRange)
            .First(l => l.Spoken.StartsWith("BTV EXIT AT:", StringComparison.Ordinal));
        Assert.Equal((field.ClickX, field.ClickY), clicks[0]);
    }

    // The exit is cleared by CLR, held and let go, then ENTER; an aircraft that takes no key is said, not taken for a cleared exit.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Clear_btv_presses_clr_then_enter(bool taken)
    {
        var landing = Nd("v2_nd_cpt_plan_zoom_landing_tab_none");
        var sent = new List<string>();
        var speech = new SpeechCapture();
        var held = new HashSet<string>();
        var input = new A350NdInput(rpn =>
            {
                sent.Add(rpn);
                if (rpn.StartsWith("1 ", StringComparison.Ordinal)) held.Add(rpn[2..]); else held.Remove(rpn[2..]);
            }, (_, _) => Task.CompletedTask,
            screen => Task.FromResult<A350ScreenReading?>(A350NdInputTests.Shown(screen, A350Unit.InnerLeft, 0)),
            _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()), (_, _, _, _) => Task.FromResult("ok"), null,
            // As the aircraft: it puts every key back but CLR, which stays until it is let go.
            taken: (_, key, _) => Task.FromResult<bool?>(taken && (key != "CLR" || !held.Any(h => h.EndsWith("_CLR)", StringComparison.Ordinal)))));
        using var form = new A350NdWindow(_ => landing, _ => Task.FromResult<A350DrawCapture?>(landing), _ => false, input,
            speech, (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows(), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await Run(form, "ClearBtvAsync");
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_CLR)", "0 (>L:INI_MCDU1_CLR)", "1 (>L:INI_MCDU1_ENTER)" },
            sent.Where(s => s.Contains("_CLR)", StringComparison.Ordinal) || s.Contains("_ENTER)", StringComparison.Ordinal)));
        Assert.Equal(!taken, speech.All.Contains(A350MfdInput.KeysNotTakenSaid));
    }

    // The owner, 2026-11-21 ("Yes, refuse"): Enter on an entry field with the box empty clicked the field and typed nothing, which left
    // it in focus and the side's MFD mouse off [A350-18]. It clicks nothing now and says so.
    [Fact]
    public async Task Enter_on_a_field_with_nothing_typed_clicks_nothing_and_says_so()
    {
        var landing = Nd("v2_nd_cpt_plan_zoom_landing_tab_none");
        var clicks = new List<(float X, float Y)>();
        var speech = new SpeechCapture();
        using var form = new A350NdWindow(_ => landing, _ => Task.FromResult<A350DrawCapture?>(landing), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))),
            speech, (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows())
        {
            Wait = _ => Task.CompletedTask,
        };
        await form.RefreshAsync(true);
        var lines = A350NdPage.Read(landing, A350BtvArming.PlanMode, A350BtvArming.ZoomRange);
        int field = lines.ToList().FindIndex(l => l.Kind == "field" && l.Spoken.StartsWith("BTV EXIT AT:", StringComparison.Ordinal));
        Assert.True(field >= 0, "the fixture shows the BTV EXIT AT field");
        form.Controls.OfType<ListBox>().Single(c => c.AccessibleName == "ND display").SelectedIndex = field;
        await Run(form, "ActivateAsync");
        Assert.Empty(clicks);
        Assert.Contains("Type the entry first", speech.Interrupts);
    }

    // The same box, emptied by Clear BTV: clicked, the KCCU's CLR, ENTER, and then ESC, or the box keeps the focus as after an entry
    // [A350-18] (found 2026-11-21 while reading the window for the change above; Clear BTV left the MFD's mouse off as arming did).
    [Fact]
    public async Task Clear_btv_lets_the_exit_box_go_with_esc()
    {
        var landing = Nd("v2_nd_cpt_plan_zoom_landing_tab_none");
        var sent = new List<string>();
        using var form = new A350NdWindow(_ => landing, _ => Task.FromResult<A350DrawCapture?>(landing), _ => false,
            A350NdInputTests.Input(sent.Add),
            new SpeechCapture(), (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows(), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await Run(form, "ClearBtvAsync");
        int enter = sent.IndexOf("1 (>L:INI_MCDU1_ENTER)"), esc = sent.IndexOf("1 (>L:INI_MCDU1_ESC)");
        Assert.True(enter >= 0, "Clear BTV presses ENTER");
        Assert.True(esc > enter, "and ESC after it");
    }

    private static Task<string?> Step(A350NdWindow form, int side, A350BtvArming.Step step) =>
        (Task<string?>)typeof(A350NdWindow).GetMethod("DoAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, new object[] { side, step })!;

    // KJFK 13L (2026-11-21): the LANDING tab already held the FMS arrival's runway, so the map is never clicked for SET LDG RWY.
    // The tab as 2.0.0 draws it holding runway 10 (TJSJ, 2026-12-22).
    [Fact]
    public async Task A_runway_the_landing_tab_holds_is_never_clicked_on_the_map()
    {
        var tab = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var clicks = new List<(float X, float Y)>();
        using var form = new A350NdWindow(_ => tab, _ => Task.FromResult<A350DrawCapture?>(tab), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))),
            new SpeechCapture(), (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows())
        {
            Wait = _ => Task.CompletedTask,
        };
        Assert.Null(await Step(form, 0, new A350BtvArming.SetLandingRunway("10")));
        Assert.Empty(clicks);
    }

    /// <summary>The window on the captain's ND, every fresh draw from <paramref name="fresh"/>, its clicks into <paramref name="clicks"/>.</summary>
    private static A350NdWindow OnDraws(A350DrawCapture latest, Func<A350DrawCapture> fresh, List<(float X, float Y)> clicks) =>
        new(_ => latest, _ => Task.FromResult<A350DrawCapture?>(fresh()), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))),
            new SpeechCapture(), (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows())
        {
            Wait = _ => Task.CompletedTask,
        };

    private static MfdLine ExitField(A350DrawCapture nd) =>
        A350NdPage.Read(nd, A350BtvArming.PlanMode, A350BtvArming.ZoomRange).Single(A350BtvArming.IsExitField);

    // TJSJ 10, 2026-12-22, 2.0.0 [A350-52]: with the MFD's note pad open the typed distance never reached the field (it stood as
    // before), the entry's ESC closed the note pad, and the same distance typed again went in ("1759 M FROM THRESHOLD").
    [Fact]
    public async Task An_exit_the_field_did_not_take_is_typed_once_more()
    {
        var none = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var set = Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(none, () => clicks.Count >= 2 ? set : none, clicks);
        Assert.Null(await Step(form, 0, new A350BtvArming.TypeExit(1759, "H6")));
        var field = ExitField(none);
        Assert.Equal(new[] { (field.ClickX, field.ClickY), (field.ClickX, field.ClickY) }, clicks);
    }

    [Fact]
    public async Task An_exit_the_field_took_is_typed_once()
    {
        var none = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var set = Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(none, () => clicks.Count >= 1 ? set : none, clicks);
        Assert.Null(await Step(form, 0, new A350BtvArming.TypeExit(1759, "H6")));
        Assert.Single(clicks);
    }

    [Fact]
    public async Task An_exit_the_field_never_takes_is_given_up_after_the_second_try()
    {
        var none = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(none, () => none, clicks);
        Assert.Equal("Exit H6 not set: the ND did not take 1759 meters. A/BRK not pressed. The MFD shows its F-PLN.",
            await Step(form, 0, new A350BtvArming.TypeExit(1759, "H6")));
        Assert.Equal(2, clicks.Count);
    }

    // OMDB 30L, 2026-12-22 (cruise): the ND's exit row read "TOO SHORT" beside the armed exit and Arm exit's read-back said nothing
    // of it. The owner the same day ("Yes, say it"): the read-back says what the row shows. The whole run on the zoomed Plan, the
    // LANDING tab holding runway 10 (TJSJ's captures): the distance typed once, A/BRK pressed once, the row read from a draw after
    // that press. The PFD is the parked one, with no autobrake on its FMA, so the run ends not armed, with the row's words in it.
    [Fact]
    public async Task Arm_exit_says_what_the_exit_row_shows()
    {
        var none = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var set = Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759");
        var tooShort = A350BtvArmingTests.WithTooShort(set);
        var exits = new A350LandingExits("TJSJ", "10", new[] { new A350ExitLine("H6", 1759, 0, 30, true, true) });
        var clicks = new List<(float X, float Y)>();
        var speech = new SpeechCapture();
        int presses = 0;
        // Here the row gains its two words only with the A/BRK press, so a row read before that press fails the test.
        using var form = new A350NdWindow(_ => none,
            _ => Task.FromResult<A350DrawCapture?>(presses > 0 ? tooShort : clicks.Count >= 1 ? set : none), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))), speech, (_, _, _) => { },
            (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, () => presses++, new Rows(),
            aircraftExits: () => Task.FromResult<A350LandingExits?>(exits), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await ReadExits(form);
        await Run(form, "ArmExitAsync");
        Assert.Equal(1, presses);
        Assert.Contains("Exit H6 not armed: the FMA shows no autobrake, not BTV. The ND shows TOO SHORT. Press Arm exit again. The MFD shows its F-PLN.",
            speech.Interrupts);
    }

    // With nothing beside the distance in the row the read-back is as it was.
    [Fact]
    public async Task Arm_exit_adds_nothing_for_an_exit_row_with_the_distance_alone()
    {
        var none = Nd("v2_nd_cpt_plan_zoom_landing_tab_10");
        var set = Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759");
        var exits = new A350LandingExits("TJSJ", "10", new[] { new A350ExitLine("H6", 1759, 0, 30, true, true) });
        var clicks = new List<(float X, float Y)>();
        var speech = new SpeechCapture();
        using var form = new A350NdWindow(_ => none, _ => Task.FromResult<A350DrawCapture?>(clicks.Count >= 1 ? set : none), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))), speech, (_, _, _) => { },
            (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, () => { }, new Rows(),
            aircraftExits: () => Task.FromResult<A350LandingExits?>(exits), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await ReadExits(form);
        await Run(form, "ArmExitAsync");
        Assert.Contains("Exit H6 not armed: the FMA shows no autobrake, not BTV. Press Arm exit again. The MFD shows its F-PLN.", speech.Interrupts);
    }

    // With no landing runway the field is grey (TJSJ, 2026-12-22, before SET LDG RWY): nothing is clicked or typed.
    [Fact]
    public async Task A_grey_exit_field_is_never_typed_into()
    {
        var grey = Nd("v2_nd_cpt_plan_zoom_landing_tab_none");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(grey, () => grey, clicks);
        Assert.Equal("BTV EXIT AT is not available: set the landing runway first.", await Step(form, 0, new A350BtvArming.TypeExit(1759, "H6")));
        Assert.Empty(clicks);
    }

    // TJSJ, 2026-12-22, the airport not in the active F-PLN ("ARPT NOT IN ACTIVE F-PLN"): the runway's menu shows SET LDG RWY grey.
    // The step says so and closes the menu.
    [Fact]
    public async Task A_grey_set_ldg_rwy_asks_for_the_airport_in_the_flight_plan()
    {
        var menu = Nd("v2_nd_cpt_plan_zoom_map_menu_not_in_fpln");
        var clicks = new List<(float X, float Y)>();
        using var form = OnDraws(menu, () => menu, clicks);
        Assert.Equal("SET LDG RWY is not available: is the airport in the flight plan?", await Step(form, 0, new A350BtvArming.SetLandingRunway("10")));
        Assert.Contains((300f, 860f), clicks);   // the first beside it; this draw never changes, so others follow
    }

    // KJFK 13L (2026-11-21): the runway's name shares its point with taxiways C1 and U1, and a click there opened their menu (SET BTV
    // EXIT, grey, no SET LDG RWY). The step says why and closes that menu, which before stayed open and took the next try's click.
    // The menu as 2.0.0 draws it (TJSJ, 2026-12-22), its first item renamed to the taxiways' one.
    [Fact]
    public async Task A_taxiways_menu_at_the_runways_name_is_closed_and_said()
    {
        var map = Nd("v2_nd_cpt_plan_zoom_map_menu_not_in_fpln");
        var taxiwayMenu = map with { Texts = map.Texts.Select(t => t.Text.Trim() == "SET LDG RWY" ? t with { Text = "SET BTV EXIT" } : t).ToList() };
        var lines = A350NdPage.Read(taxiwayMenu, A350BtvArming.PlanMode, A350BtvArming.ZoomRange);
        Assert.Equal("SET BTV EXIT, grey", lines.First(l => l.Kind == "menu").Spoken);
        string runway = System.Text.RegularExpressions.Regex.Match(lines.First(l => l.Kind == "map" && l.Spoken.StartsWith("Runway ", StringComparison.Ordinal)).Spoken,
            @"^Runway (\S+)").Groups[1].Value;
        var clicks = new List<(float X, float Y)>();
        using var form = new A350NdWindow(_ => taxiwayMenu, _ => Task.FromResult<A350DrawCapture?>(taxiwayMenu), _ => false,
            A350NdInputTests.Input(_ => { }, (_, x, y) => clicks.Add((x, y))),
            new SpeechCapture(), (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows())
        {
            Wait = _ => Task.CompletedTask,
        };
        Assert.Equal(A350BtvArming.HiddenRunwaySentence(runway), await Step(form, 0, new A350BtvArming.SetLandingRunway(runway)));
        Assert.Contains((300f, 860f), clicks);   // the first beside it; this draw never changes, so others follow
    }

    // Re-review M2: a step finds what it clicks in a fresh draw only. With the fresh draw failing, the monitor's draw from before the step
    // (its LANDING tab, its BTV EXIT AT field) is never clicked: the step fails as the map's tab not opening.
    [Fact]
    public async Task A_btv_step_never_clicks_a_draw_from_before_it()
    {
        // The monitor's latest is the airport map at the zoom with its panel open (2.0.0 has no LANDING tab capture yet: the step's
        // tab click would be found on it); every fresh draw fails.
        var latest = Nd("v2_nd_cpt_plan_zoom_airport");
        var torn = latest with { Error = "torn" };
        var clicks = new List<int>();
        var speech = new SpeechCapture();
        using var form = new A350NdWindow(_ => latest, _ => Task.FromResult<A350DrawCapture?>(torn), _ => false,
            A350NdInputTests.Input(_ => { }, (view, _, _) => clicks.Add(view.Unit == A350Unit.InnerLeft ? 0 : 1)),
            speech, (_, _, _) => { }, (_, mode) => mode ? A350BtvArming.PlanMode : A350BtvArming.ZoomRange, null, new Rows(), pfdLatest: GroundPfd)
        {
            Wait = _ => Task.CompletedTask,
        };
        await Run(form, "ClearBtvAsync");
        Assert.Empty(clicks);
        Assert.Contains(speech.Interrupts, s => s.StartsWith("The map's LANDING tab did not open.", StringComparison.Ordinal));
    }
}
