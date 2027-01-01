using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The ND window while BTV's steps run (review of PR 392): the exit the pilot chose stays chosen, no key of the window breaks into the
/// steps, the KCCU stays the window's until they are done [A350-54], and a run never ends with the ND left on the zoomed Plan.
/// </summary>
public class A350NdWindowStepsTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Arc = 3, Range = 5;

    private static A350DrawCapture Nd(string name) => A350Fixtures.OwnOf(name + ".json", "ND")!;
    private static A350DrawCapture? GroundPfd(int side) => A350Fixtures.OwnOf(side == 0 ? "v2_pfd_cpt_ground.json" : "v2_pfd_fo_ground.json", "PFD");

    private static A350LandingExits Exits(params (string Name, double Metres)[] exits) =>
        new("TJSJ", "10", exits.Select(e => new A350ExitLine(e.Name, e.Metres, 0, 30, true, true)).ToList());

    private static readonly A350LandingExits Four = Exits(("H3", 640), ("H4", 998), ("H5", 1400), ("H6", 1759));

    /// <summary>The window on an ND whose knobs turn as they are set, its clicks and KCCU keys recorded, and the MFD's input at the same
    /// KCCU.</summary>
    private sealed class Rig : IDisposable
    {
        public readonly A350NdWindow Window;
        public readonly A350MfdInput Mfd;
        public readonly SpeechCapture Speech = new();
        public readonly List<string> Sent = new();
        public readonly List<(float X, float Y)> Clicks = new();
        public readonly Dictionary<bool, int> Knobs = new() { [true] = Arc, [false] = Range };
        public readonly List<(bool Mode, int Position)> Turned = new();

        /// <summary>What the aircraft answers for its own exits, by the number of the question.</summary>
        public Func<int, A350LandingExits?> Own = _ => Four;
        private int _asked;

        /// <summary>What the pilot does meanwhile: at each wait of the steps, and at each read of the PFD.</summary>
        public Action? AtWait, AtPfd;
        public Func<A350DrawCapture?> Pfd = () => GroundPfd(0);
        public Func<Rig, A350DrawCapture> Draw = _ => Nd("v2_nd_cpt_arc_20");

        /// <summary>Another aircraft was loaded.</summary>
        public bool Gone;

        /// <summary>A/BRK's presses, and what the pilot does in the waits of the ND input's own keys.</summary>
        public int BrakePresses;
        public Action? AtKeys;

        public Rig()
        {
            var turn = new A350KccuTurn();
            Task<A350ScreenReading?> Read(A350Screen screen) => Task.FromResult<A350ScreenReading?>(A350NdInputTests.Shown(screen, A350Unit.InnerLeft, 0));
            var input = new A350NdInput(Sent.Add, (_, _) => { AtKeys?.Invoke(); return Task.CompletedTask; }, Read,
                _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()),
                (_, x, y, _) => { Clicks.Add((x, y)); return Task.FromResult("ok"); },
                (_, _, _, _, _, _) => { Sent.Add("drag"); return Task.FromResult("ok"); }, turn, () => Gone);
            Mfd = new A350MfdInput(Sent.Add, (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(true), null, turn);
            Window = new A350NdWindow(_ => Draw(this), _ => Task.FromResult<A350DrawCapture?>(Draw(this)), _ => false, input, Speech,
                (_, mode, position) => { Turned.Add((mode, (int)position)); Knobs[mode] = (int)position; }, (_, mode) => Knobs[mode], () => BrakePresses++, null,
                aircraftExits: () => Task.FromResult(Own(_asked++)),
                pfdNow: _ => { AtPfd?.Invoke(); return Task.FromResult(Pfd()); }, aircraftGone: () => Gone)
            {
                Wait = _ => { AtWait?.Invoke(); return Task.CompletedTask; },
            };
        }

        public Task Run(string method) => (Task)typeof(A350NdWindow).GetMethod(method, Hidden)!.Invoke(Window, null)!;

        public Task ReadExits() => (Task)typeof(A350NdWindow).GetMethod("ReadExitsAsync", Hidden)!.Invoke(Window, new object[] { 0 })!;

        public void Press(Keys keys)
        {
            Window.ActiveControl = Window.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();
            typeof(A350NdWindow).GetMethod("ProcessCmdKey", Hidden)!.Invoke(Window, new object[] { new Message(), keys });
        }

        public ComboBox Box(string name) => Window.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>().Prepend(c))
            .OfType<ComboBox>().Single(c => c.AccessibleName == name);

        public void Pick(string box, int position)
        {
            Box(box).SelectedIndex = position;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", Hidden)!.Invoke(Box(box), new object[] { EventArgs.Empty });
        }

        /// <summary>The list on a line that can be pressed.</summary>
        public async Task SelectPressable()
        {
            await Window.RefreshAsync(false);
            var list = Window.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();
            var lines = A350NdPage.Read(Draw(this), Knobs[true], Knobs[false]);
            list.SelectedIndex = lines.ToList().FindIndex(l => l.ClickX >= 0 && l.Kind != "field");
            Assert.True(list.SelectedIndex >= 0, "the fixture shows a line to press");
        }

        public void Dispose() => Window.Dispose();
    }

    // OTHH's exit typed from the stand at OMDB, 2026-12-25: CLR and ENTER left it there, and Clear BTV said "BTV off." alone.
    [Fact]
    public async Task Clear_btv_says_the_exit_the_nd_keeps()
    {
        using var rig = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759") };
        await rig.Run("ClearBtvAsync");
        Assert.Contains(rig.Speech.All, s => s.StartsWith("BTV off. The ND keeps the exit, 1759 M", StringComparison.Ordinal));
        using var none = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_landing_tab_none") };
        await none.Run("ClearBtvAsync");
        Assert.Contains(none.Speech.All, s => s.StartsWith("BTV off.", StringComparison.Ordinal) && !s.Contains("exit", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("BTV", "BTV EXIT AT: 900 M FROM THRESHOLD, cyan", true, "BTV still armed. The ND keeps the exit, 900 M FROM THRESHOLD.")]
    [InlineData(null, "BTV EXIT AT: 900 M FROM THRESHOLD, cyan", true, "BTV off.")]      // A/BRK, pressed after the keys, wiped it
    [InlineData("BRK RTO", "BTV EXIT AT: 900 M FROM THRESHOLD, cyan", false, "BTV off. The ND keeps the exit, 900 M FROM THRESHOLD.")]
    [InlineData(null, "BTV EXIT AT: none M FROM THRESHOLD, cyan", false, "BTV off.")]
    [InlineData(null, null, false, "BTV off.")]
    public void Clear_btvs_sentence(string? autobrake, string? field, bool wasArmed, string said) =>
        Assert.Equal(said, A350BtvArming.ClearedSentence(autobrake, field, wasArmed, A350BtvArming.PlanMode, A350BtvArming.ZoomRange));

    // A 0 for BTV EXIT AT, the same day: the box kept its figure, and the window said only where the MFD was.
    [Theory]
    [InlineData("0", true)]
    [InlineData("175", true)]       // (a part of the figure is not the figure)
    [InlineData("1759", false)]
    public async Task An_entry_the_nd_does_not_take_is_said(string typed, bool refused)
    {
        using var rig = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759") };
        rig.Knobs[true] = A350BtvArming.PlanMode;
        rig.Knobs[false] = A350BtvArming.ZoomRange;
        await rig.Window.RefreshAsync(false);
        var list = rig.Window.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();
        list.SelectedIndex = A350NdPage.Read(rig.Draw(rig), A350BtvArming.PlanMode, A350BtvArming.ZoomRange).ToList().FindIndex(A350BtvArming.IsExitField);
        rig.Window.Controls.OfType<TextBox>().Single(b => b.AccessibleName!.StartsWith("Text:", StringComparison.Ordinal)).Text = typed;
        await rig.Run("ActivateAsync");
        Assert.Equal(refused, rig.Speech.All.Any(s => s.StartsWith("No change, BTV EXIT AT: 1759 M", StringComparison.Ordinal)));
    }

    // The box was refilled with its first exit selected, so a second Arm exit after a refusal armed an exit the pilot never chose.
    [Fact]
    public async Task A_refused_arm_exit_leaves_the_chosen_exit_in_the_box()
    {
        using var rig = new Rig { Pfd = () => null };
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 2;
        await rig.Run("ArmExitAsync");
        Assert.Contains("The autobrake could not be read.", rig.Speech.Interrupts[^1]);
        Assert.Equal("H5, 1400 m", rig.Box("BTV exit").SelectedItem);
    }

    [Fact]
    public async Task After_arm_exit_the_box_holds_the_exit_that_was_armed()
    {
        using var rig = new Rig();
        rig.Draw = r => Nd(r.Clicks.Count >= 1 ? "v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759" : "v2_nd_cpt_plan_zoom_landing_tab_10");
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        await rig.Run("ArmExitAsync");
        Assert.Equal("H6, 1759 m", rig.Box("BTV exit").SelectedItem);
    }

    // OTHH from about 95 NM, 2026-12-24 13:49: the zoomed Plan still said ARPT MAP LOADING after the eight seconds given to the map's
    // names, and Arm exit said "Runway 34L is not on the airport map."; the next press, with the map loaded, armed BTV.
    [Fact]
    public async Task Arm_exit_waits_while_the_airport_map_loads()
    {
        int zoomedDraws = 0;
        using var rig = new Rig();
        rig.Draw = r => Nd(r.Clicks.Count >= 1 ? "v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759"
            : r.Knobs[true] == A350BtvArming.PlanMode && r.Knobs[false] == A350BtvArming.ZoomRange && ++zoomedDraws > 50
                ? "v2_nd_cpt_plan_zoom_landing_tab_10" : "v2_nd_cpt_plan_zoom_loading");
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        await rig.Run("ArmExitAsync");
        Assert.Single(rig.Speech.All, s => s == A350BtvArming.LoadingSentence);
        Assert.DoesNotContain(rig.Speech.All, s => s.Contains("not on the airport map", StringComparison.Ordinal));
        Assert.StartsWith("Exit H6 not armed: the FMA shows", rig.Speech.Interrupts[^1]);   // the run went to its end (the parked PFD arms none)
    }

    [Fact]
    public async Task A_map_that_never_loads_is_said_and_the_nd_goes_back()
    {
        using var rig = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_loading") };
        await rig.ReadExits();
        await rig.Run("ArmExitAsync");
        Assert.Equal("The airport map is still loading: try again in a moment. ND back to Arc, 10 NM.", rig.Speech.Interrupts[^1]);
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
        Assert.Empty(rig.Clicks);

        // Read exits with no exits of the aircraft's own says the same, not that the runway has none.
        rig.Own = _ => null;
        await rig.ReadExits();
        Assert.Equal("The airport map is still loading: try again in a moment.", rig.Speech.All[^1]);
    }

    // Closed while the map loaded, the run held the KCCU up to a minute and then typed the exit all the same.
    [Theory]
    [InlineData("ArmExitAsync")]
    [InlineData("ClearBtvAsync")]
    public async Task Closing_the_window_ends_a_run_that_waits_for_the_map(string run)
    {
        var rig = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_loading") };
        await rig.ReadExits();
        int zoomed = 0;
        rig.AtWait = () => { if (rig.Knobs[true] == A350BtvArming.PlanMode && ++zoomed == 10) rig.Window.Dispose(); };
        await rig.Run(run);
        Assert.InRange(zoomed, 10, 12);
        Assert.Empty(rig.Clicks);
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
        Assert.Null(rig.Mfd.HeldElsewhere);
        Assert.Equal("Stopped: the ND window was closed. ND back to Arc, 10 NM.", rig.Speech.Interrupts[^1]);
    }

    // The aircraft switched: the window is closed with it, and nothing more is turned, pressed or said in the one that follows.
    [Theory]
    [InlineData("ArmExitAsync")]
    [InlineData("ClearBtvAsync")]
    public async Task Another_aircraft_ends_a_run_with_nothing_more_turned_or_said(string run)
    {
        var rig = new Rig { Draw = _ => Nd("v2_nd_cpt_plan_zoom_loading") };
        await rig.ReadExits();
        int zoomed = 0, turned = 0, said = 0, sent = 0;
        rig.AtWait = () =>
        {
            if (rig.Knobs[true] != A350BtvArming.PlanMode || ++zoomed != 10) return;
            rig.Gone = true;
            rig.Window.Dispose();
            (turned, said, sent) = (rig.Turned.Count, rig.Speech.All.Count(), rig.Sent.Count);
        };
        await rig.Run(run);
        Assert.InRange(zoomed, 10, 12);
        Assert.Equal((turned, said, sent), (rig.Turned.Count, rig.Speech.All.Count(), rig.Sent.Count));
        Assert.Empty(rig.Clicks);
        Assert.Null(rig.Mfd.HeldElsewhere);
    }

    [Fact]
    public async Task Closing_the_window_while_the_exits_are_read_puts_the_nd_back_and_says_nothing_more()
    {
        var rig = new Rig { Own = _ => null, Draw = _ => Nd("v2_nd_cpt_plan_zoom_loading") };
        rig.AtWait = () => { if (rig.Knobs[true] == A350BtvArming.PlanMode) rig.Window.Dispose(); };
        await rig.ReadExits();
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
        Assert.DoesNotContain(rig.Speech.All, s => s.Contains("still loading", StringComparison.Ordinal) || s.Contains("no exits", StringComparison.Ordinal));
    }

    /// <summary>The parked PFD with BTV's word on its FMA.</summary>
    private static A350DrawCapture BtvPfd()
    {
        var ground = GroundPfd(0)!;
        return ground with { Texts = ground.Texts.Append(ground.Texts.First() with { Text = "BTV", X = 80, Y = 30, LocalX = 80, LocalY = 30, Clipped = false }).ToList() };
    }

    private static Rig ArmedOnBtv()
    {
        var rig = new Rig { Pfd = BtvPfd };
        rig.Draw = r => Nd(r.Clicks.Count >= 1 ? "v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759" : "v2_nd_cpt_plan_zoom_landing_tab_10");
        return rig;
    }

    // With BTV armed A/BRK goes off first [A350-51]. Closed in that press's own second and a half, only "Stopped" was said: BTV was off
    // and the pilot never heard it.
    [Fact]
    public async Task Closing_the_window_just_after_a_brk_went_off_says_the_autobrake_is_off()
    {
        var rig = ArmedOnBtv();
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        rig.AtWait = () => { if (rig.BrakePresses == 1) rig.Window.Dispose(); };
        await rig.Run("ArmExitAsync");
        Assert.Equal(1, rig.BrakePresses);
        Assert.StartsWith("Stopped: the ND window was closed. The autobrake is off now.", rig.Speech.Interrupts[^1]);
    }

    // From the last A/BRK press on a run goes to its end: a button refused as busy meanwhile took that away, and the close said the
    // autobrake was off after the press that armed it.
    [Theory]
    [InlineData("ArmExitAsync")]
    [InlineData("ClearBtvAsync")]
    public async Task A_refused_button_after_the_last_a_brk_press_leaves_the_run_to_its_end(string button)
    {
        var rig = ArmedOnBtv();
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        bool pressed = false;
        rig.AtWait = () =>
        {
            if (rig.BrakePresses != 2 || pressed) return;
            pressed = true;
            rig.Run(button);
            Assert.Equal(A350NdWindow.StillBusy, rig.Speech.Interrupts[^1]);
            rig.Window.Dispose();
        };
        await rig.Run("ArmExitAsync");
        Assert.True(pressed);
        Assert.DoesNotContain(rig.Speech.All, s => s.StartsWith("Stopped", StringComparison.Ordinal));
        Assert.StartsWith("BTV armed, exit H6", rig.Speech.Interrupts[^1]);
    }

    // The aircraft switched while the PFD was read: "The autobrake could not be read." was said in the next one.
    [Theory]
    [InlineData("ArmExitAsync")]
    [InlineData("ClearBtvAsync")]
    public async Task Another_aircraft_loaded_while_the_pfd_is_read_is_told_nothing(string run)
    {
        var rig = new Rig { Pfd = () => null };
        await rig.ReadExits();
        int said = 0;
        rig.AtPfd = () => { rig.Gone = true; rig.Window.Dispose(); said = rig.Speech.All.Count(); };
        await rig.Run(run);
        Assert.Equal(said, rig.Speech.All.Count());
        Assert.Empty(rig.Sent);
    }

    // The aircraft switched while an entry was typed: the rest of its keys went to the next one, which may be an A350 too.
    [Fact]
    public async Task Another_aircraft_loaded_while_an_entry_is_typed_gets_none_of_its_keys()
    {
        var rig = ArmedOnBtv();
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        int sent = 0, said = 0;
        rig.AtKeys = () =>
        {
            if (rig.Gone || !rig.Sent.Any(s => s.StartsWith("1 ", StringComparison.Ordinal) && s.EndsWith("_7)", StringComparison.Ordinal))) return;
            rig.Gone = true;
            rig.Window.Dispose();
            (sent, said) = (rig.Sent.Count, rig.Speech.All.Count());
        };
        await rig.Run("ArmExitAsync");
        Assert.True(rig.Gone, string.Join("; ", rig.Sent));
        Assert.DoesNotContain(rig.Sent.Skip(sent), s => !s.StartsWith("0 ", StringComparison.Ordinal));   // a key held down is still let go
        Assert.Equal(said, rig.Speech.All.Count());
    }

    [Fact]
    public async Task Another_aircraft_loaded_while_a_line_is_pressed_is_neither_clicked_nor_told()
    {
        var rig = new Rig();
        await rig.SelectPressable();
        int said = 0;
        rig.AtKeys = () => { rig.Gone = true; rig.Window.Dispose(); said = rig.Speech.All.Count(); };
        await rig.Run("ActivateAsync");
        Assert.True(rig.Gone);
        Assert.Empty(rig.Clicks);
        Assert.Equal(said, rig.Speech.All.Count());
    }

    // Read exits changed nothing the pilot has to hear of: closed at any moment of it, it says no list.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Closing_the_window_while_the_exits_are_asked_for_speaks_no_list(int question)
    {
        var rig = new Rig();
        int asked = 0;
        rig.Own = _ =>
        {
            if (++asked == question) rig.Window.Dispose();
            return asked >= question ? Four : null;
        };
        await rig.ReadExits();
        Assert.Equal(question, asked);
        Assert.DoesNotContain(rig.Speech.All, s => s.StartsWith("Runway 10 exits:", StringComparison.Ordinal));
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
    }

    // The exit is found again as Arm exit finds it: by its name, at its distance now; gone, the first one is selected.
    [Fact]
    public async Task Reading_the_exits_again_finds_the_chosen_one_by_its_name()
    {
        using var rig = new Rig();
        rig.Own = n => n switch { 0 => Four, 1 => Exits(("H4", 1001), ("H5", 1403), ("H6", 1762)), _ => Exits(("H4", 1001), ("H6", 1762)) };
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 2;
        await rig.ReadExits();
        Assert.Equal("H5, 1403 m", rig.Box("BTV exit").SelectedItem);
        await rig.ReadExits();
        Assert.Equal("H4, 1001 m", rig.Box("BTV exit").SelectedItem);
    }

    // A key pressed in one of the 600 ms waits between the steps closed a menu, moved the map or took the focus from the exit's box.
    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.PageDown)]
    [InlineData(Keys.PageUp)]
    [InlineData(Keys.Back)]
    [InlineData(Keys.Alt | Keys.X)]
    [InlineData(Keys.Control | Keys.Up)]
    public async Task A_key_pressed_while_the_exits_are_read_presses_nothing_and_says_so(Keys keys)
    {
        using var rig = new Rig { Own = n => n == 0 ? null : Four };   // the map is put on the ND first: waits
        await rig.SelectPressable();
        bool pressed = false;
        rig.AtWait = () =>
        {
            if (pressed) return;
            pressed = true;
            rig.Press(keys);
        };
        await rig.ReadExits();
        Assert.True(pressed, "the read waits");
        Assert.Contains(A350NdWindow.StillBusy, rig.Speech.Interrupts);
        Assert.Empty(rig.Clicks);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public async Task A_knob_turned_while_the_exits_are_read_stays_where_the_steps_need_it()
    {
        using var rig = new Rig { Own = n => n == 0 ? null : Four };
        bool picked = false;
        rig.AtWait = () =>
        {
            if (picked || rig.Knobs[true] != A350BtvArming.PlanMode) return;
            picked = true;
            rig.Pick("ND mode", 1);
            Assert.Equal(A350BtvArming.PlanMode, rig.Box("ND mode").SelectedIndex);   // the box shows the knob, not the refused pick
        };
        await rig.ReadExits();
        Assert.True(picked);
        Assert.Contains(A350NdWindow.StillBusy, rig.Speech.Interrupts);
        Assert.DoesNotContain((true, 1), rig.Turned);
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
    }

    // Enter on a line while Arm exit read the PFD took the ND, the run refused itself as busy, and the ND stayed on the zoomed Plan.
    [Fact]
    public async Task A_press_while_arm_exit_reads_the_pfd_neither_stops_it_nor_leaves_the_nd_in_plan()
    {
        // The aircraft holds its exits only once the map has been on the ND, so Arm exit is on the zoom as it reads the PFD.
        using var rig = new Rig { Own = n => n == 1 ? null : Four };
        rig.Draw = r => Nd(r.Clicks.Count >= 1 ? "v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759" : "v2_nd_cpt_plan_zoom_landing_tab_10");
        await rig.SelectPressable();
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        bool pressed = false;
        int clicked = -1;
        rig.AtPfd = () =>
        {
            if (pressed) return;
            pressed = true;
            Assert.Equal(A350BtvArming.PlanMode, rig.Knobs[true]);
            rig.Press(Keys.Enter);
            clicked = rig.Clicks.Count;
        };
        await rig.Run("ArmExitAsync");
        Assert.Equal(0, clicked);   // Enter clicked nothing
        Assert.Contains(A350NdWindow.StillBusy, rig.Speech.Interrupts);
        Assert.Contains(rig.Speech.Interrupts, s => s.StartsWith("Exit H6 not armed: the FMA shows no autobrake", StringComparison.Ordinal));   // it ran to its end
        Assert.Equal((Arc, Range), (rig.Knobs[true], rig.Knobs[false]));
    }

    // From the press to the ND put back the KCCU is the ND window's, the waits between its steps too.
    [Fact]
    public async Task Arm_exit_has_the_kccu_until_its_steps_are_done()
    {
        using var rig = new Rig();
        rig.Draw = r => Nd(r.Clicks.Count >= 1 ? "v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759" : "v2_nd_cpt_plan_zoom_landing_tab_10");
        await rig.ReadExits();
        rig.Box("BTV exit").SelectedIndex = 3;
        var held = new List<bool>();
        rig.AtWait = () => { if (rig.Knobs[true] == A350BtvArming.PlanMode) held.Add(rig.Mfd.HeldElsewhere != null); };
        rig.AtPfd = () => held.Add(rig.Mfd.HeldElsewhere != null || held.Count > 0);   // the read-back after the steps no longer needs it
        await rig.Run("ArmExitAsync");
        Assert.True(held.Count > 3);
        Assert.All(held, Assert.True);
        Assert.Null(rig.Mfd.HeldElsewhere);
    }

    [Fact]
    public async Task While_another_window_has_the_kccu_the_nd_window_presses_nothing_and_says_whose_it_is()
    {
        using var rig = new Rig();
        await rig.SelectPressable();
        await rig.ReadExits();
        using (rig.Mfd.Hold())
        {
            int said = 0;
            foreach (var act in new Func<Task>[]
            {
                () => { rig.Press(Keys.Enter); return Task.CompletedTask; }, () => { rig.Press(Keys.PageDown); return Task.CompletedTask; },
                () => { rig.Press(Keys.Control | Keys.Left); return Task.CompletedTask; }, () => rig.Run("ArmExitAsync"), () => rig.Run("ClearBtvAsync"),
            })
            {
                await act();
                Assert.Equal(++said, rig.Speech.Interrupts.Count(s => s == "The MFD window is still using the KCCU: try again when it is done"));
            }
            await rig.ReadExits();   // presses no KCCU key: it goes on
            Assert.Contains(rig.Speech.All, s => s.StartsWith("Runway 10 exits:", StringComparison.Ordinal));
        }
        Assert.Empty(rig.Clicks);
        Assert.Empty(rig.Sent);
        Assert.Empty(rig.Turned);
    }

    private static MSFSBlindAssist.Forms.DisplayListBox ListOf(Rig rig) => rig.Window.Controls.OfType<MSFSBlindAssist.Forms.DisplayListBox>().Single();

    private static async Task EnterOn(Rig rig, string row)
    {
        var list = ListOf(rig);
        list.SelectedIndex = list.Items.Cast<object>().Select(i => i.ToString()!).ToList().FindIndex(i => i.StartsWith(row, StringComparison.Ordinal));
        Assert.True(list.SelectedIndex >= 0, row);
        await rig.Run("ActivateAsync");
    }

    // A name with no menu of its own (a navaid: OMDB on the arc, 2026-12-25) answered Enter with silence.
    [Theory]
    [InlineData(0, "No menu there")]   // none comes
    [InlineData(1, null)]              // drawn at the first read
    [InlineData(2, null)]              // drawn after it
    public async Task Enter_on_a_name_without_a_menu_says_so(int waits, string? said)
    {
        using var rig = new Rig();
        var open = Nd("v2_nd_arc_wpt_menu");
        int waited = 0;
        rig.AtWait = () => waited++;
        rig.Draw = r => r.Clicks.Count > 0 && waits > 0 && waited >= waits ? open : Nd("v2_nd_cpt_arc_20");
        await rig.Window.RefreshAsync(false);
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_arc_20"), Arc, Range);
        int opening = rig.Speech.All.Count;
        await EnterOn(rig, lines.First(l => l.Kind == "map").Spoken);
        // The menu's recording shows TCAS STBY, the map's does not: a message that comes with a press is said too.
        Assert.Equal(new[] { said ?? "TCAS STBY, white" }, rig.Speech.All.Skip(opening).ToArray());
    }

    // The side switched within the seconds the ND's answers to a press are listened for (OTHH's map, 2026-12-25).
    [Fact]
    public async Task The_other_sides_nd_is_no_news_on_this_one()
    {
        using var rig = new Rig();
        rig.Draw = r => Nd(r.Box("Side").SelectedIndex == 1 ? "v2_nd_btv_set" : "v2_nd_arpt_loading");
        await rig.Window.RefreshAsync(false);
        typeof(A350NdWindow).GetField("_answersUntil", Hidden)!.SetValue(rig.Window, long.MaxValue);
        rig.Box("Side").SelectedIndex = 1;
        await rig.Window.RefreshAsync(false);
        Assert.DoesNotContain(rig.Speech.All, s => s.StartsWith("Airport: ", StringComparison.Ordinal) || s.StartsWith("BTV exit: ", StringComparison.Ordinal));
    }

    // Back on the captain's side with the ARPT SEL tab open there (live 2026-12-25): "ARPT SEL tab, selected", with nothing pressed.
    [Fact]
    public async Task An_open_tab_is_said_when_it_opens_not_when_the_side_is_switched()
    {
        using var rig = new Rig();
        rig.Draw = r => Nd(r.Box("Side").SelectedIndex == 1 ? "v2_nd_btv_set_landing" : "v2_nd_cpt_arc_20");
        await rig.Window.RefreshAsync(false);
        rig.Box("Side").SelectedIndex = 1;
        await rig.Window.RefreshAsync(false);
        Assert.DoesNotContain(rig.Speech.All, s => s.Contains(" tab, selected", StringComparison.Ordinal));
        rig.Draw = _ => Nd("v2_nd_cpt_arc_20");
        await rig.Window.RefreshAsync(false);
        rig.Draw = _ => Nd("v2_nd_btv_set_landing");
        await rig.Window.RefreshAsync(false);
        Assert.Contains(rig.Speech.All, s => s.StartsWith("LANDING tab, selected", StringComparison.Ordinal));
    }

    // SET BTV EXIT on OTHH's map (2026-12-25): the window says the exit, and stands on the taxiway the menu was opened from, now the exit.
    [Fact]
    public async Task Setting_an_exit_says_it_and_returns_to_its_taxiway()
    {
        using var rig = new Rig();
        rig.Draw = _ => Nd("v2_nd_arpt_loading");
        await rig.Window.RefreshAsync(false);
        rig.Draw = _ => Nd("v2_nd_btv_ice");
        await rig.Window.RefreshAsync(false);
        Assert.Contains("Airport: HAMAD INTL OTHH DOH", rig.Speech.All);
        rig.Draw = r => Nd(r.Clicks.Count == 0 ? "v2_nd_btv_ice" : r.Clicks.Count == 1 ? "v2_nd_btv_unset_menu" : "v2_nd_btv_set_landing");
        await EnterOn(rig, "Taxiway L6 (BTV exit)");
        Assert.Equal("UNSET BTV EXIT", ListOf(rig).SelectedItem!.ToString());
        await rig.Run("ActivateAsync");
        Assert.StartsWith("Taxiway L6, yellow:", ListOf(rig).SelectedItem!.ToString());
        Assert.Contains("BTV exit: M10, 2636 M, green", rig.Speech.All);
    }

    // With a menu open the aircraft only closes it on a click elsewhere (Taxiway U at OMDB, 2026-12-25): Enter on a name asks for its menu.
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "No menu there")]
    public async Task Enter_on_a_name_with_another_menu_open_goes_on_to_its_own(bool opens, string? said)
    {
        using var rig = new Rig { Knobs = { [false] = 0 } };
        rig.Draw = r => r.Clicks.Count switch { 0 => Nd("v2_nd_two_menus"), 1 => Nd("v2_nd_cross_flag"), _ => opens ? Nd("v2_nd_wpt_menu") : Nd("v2_nd_cross_flag") };
        await rig.Window.RefreshAsync(false);
        int opening = rig.Speech.All.Count;
        await EnterOn(rig, "Taxiway U");
        Assert.Equal(2, rig.Clicks.Count);
        Assert.Equal(rig.Clicks[0], rig.Clicks[1]);
        // The recordings have another tab open each, which says itself.
        Assert.Equal(said == null ? Array.Empty<string>() : new[] { said }, rig.Speech.All.Skip(opening).Where(s => !s.EndsWith("tab, selected", StringComparison.Ordinal)).ToArray());
    }

    // A point's menu goes with a click beside it, and on the airport map that same click opens the map's own menu there, which the next
    // one closes (the module's ND::DrawNDInstance and OANSDisplayRenderer::handleContextMenuClick, 2.0.0).
    [Fact]
    public async Task Close_menu_clicks_beside_it_until_none_is_left()
    {
        using var rig = new Rig { Knobs = { [false] = 0 } };
        var mapMenu = Nd("v2_nd_map_menu");
        var items = A350NdPage.Read(mapMenu).Where(l => l.Kind == "menu").Select(l => l.Spoken.Split(',')[0]).ToList();
        var noMenu = mapMenu with { Texts = mapMenu.Texts.Select(t => items.Contains(t.Text) && t.Y < 765 ? t with { Text = " " } : t).ToList() };
        rig.Draw = r => r.Clicks.Count switch { 1 => Nd("v2_nd_wpt_menu"), 2 => mapMenu, _ => noMenu };
        await rig.Window.RefreshAsync(false);
        int opening = rig.Speech.All.Count;   // the tab that is up
        await EnterOn(rig, "Stand B2");
        Assert.Equal("Menu of OMDB30R, green", ListOf(rig).SelectedItem!.ToString());
        Assert.Equal(new[] { "DELETE *", "DATA", "Close menu", "MAP DATA tab" }, ListOf(rig).Items.Cast<object>().Skip(3).Take(4).Select(i => i.ToString()));

        var seen = new List<string>();
        rig.AtWait = () => seen.Add(ListOf(rig).SelectedItem!.ToString()!);
        await EnterOn(rig, "Close menu");
        Assert.Equal(3, rig.Clicks.Count);
        Assert.All(seen, s => Assert.Equal("Close menu", s));   // the menu that comes and goes meanwhile is never landed on
        Assert.StartsWith("Stand B2,", ListOf(rig).SelectedItem!.ToString());
        Assert.Empty(rig.Speech.All.Skip(opening));
        // Each click on the map, clear of the open function panel, of the menu it closes and of every name.
        Assert.All(rig.Clicks.Skip(1), c => Assert.True(c.Y < 740 && c.X is > 0 and < 836, $"{c}"));
        Assert.False(rig.Clicks[1] is { X: > 350 and < 690, Y: > 380 and < 600 }, $"{rig.Clicks[1]}");
        Assert.False(rig.Clicks[2] is { X: > 330 and < 660, Y: > 340 and < 710 }, $"{rig.Clicks[2]}");
        Assert.All(rig.Clicks.Skip(1), c => Assert.DoesNotContain(Nd("v2_nd_cross_flag").Texts, t => Math.Abs(t.X - c.X) < 30 && Math.Abs(t.Y - c.Y) < 30));
    }

    [Fact]
    public async Task A_menu_that_stays_open_is_said()
    {
        using var rig = new Rig { Knobs = { [false] = 0 } };
        rig.Draw = _ => Nd("v2_nd_after_menu");
        await rig.Window.RefreshAsync(false);
        await EnterOn(rig, "Close menu");
        Assert.InRange(rig.Clicks.Count, 2, 4);
        Assert.Equal(rig.Clicks.Count, rig.Clicks.Distinct().Count());   // never the same point twice
        Assert.Equal("The menu is still open", Assert.Single(rig.Speech.Interrupts));
    }

    // The function panel's list closes with the button that opened it: no row of the window's own there, nor with no menu open.
    [Theory]
    [InlineData("v2_nd_mapdata_rwy_list")]
    [InlineData("v2_nd_cross_flag")]
    public async Task Only_a_menu_on_the_map_has_a_close_row(string fixture)
    {
        using var rig = new Rig { Knobs = { [false] = 0 } };
        rig.Draw = _ => Nd(fixture);
        await rig.Window.RefreshAsync(false);
        Assert.DoesNotContain("Close menu", ListOf(rig).Items.Cast<object>().Select(i => i.ToString()));
    }
}
