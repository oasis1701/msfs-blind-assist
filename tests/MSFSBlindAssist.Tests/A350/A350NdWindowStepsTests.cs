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

        public Rig()
        {
            var turn = new A350KccuTurn();
            Task<A350ScreenReading?> Read(A350Screen screen) => Task.FromResult<A350ScreenReading?>(A350NdInputTests.Shown(screen, A350Unit.InnerLeft, 0));
            var input = new A350NdInput(Sent.Add, (_, _) => Task.CompletedTask, Read,
                _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()),
                (_, x, y, _) => { Clicks.Add((x, y)); return Task.FromResult("ok"); },
                (_, _, _, _, _, _) => { Sent.Add("drag"); return Task.FromResult("ok"); }, turn);
            Mfd = new A350MfdInput(Sent.Add, (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(true), null, turn);
            Window = new A350NdWindow(_ => Draw(this), _ => Task.FromResult<A350DrawCapture?>(Draw(this)), _ => false, input, Speech,
                (_, mode, position) => { Turned.Add((mode, (int)position)); Knobs[mode] = (int)position; }, (_, mode) => Knobs[mode], () => { }, null,
                aircraftExits: () => Task.FromResult(Own(_asked++)),
                pfdNow: _ => { AtPfd?.Invoke(); return Task.FromResult(Pfd()); })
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
}
