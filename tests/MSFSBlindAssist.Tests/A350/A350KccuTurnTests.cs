using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// One turn at the KCCU for the ND, the MFD and the mailbox window [A350-54] (review of PR 392): each had an input of its own with a
/// busy flag of its own, though all three move the same cursor and type on the same keys, so a page opened in the MFD window while the
/// ND window armed a BTV exit took the exit's digits and ENTER into its active field.
/// </summary>
public class A350KccuTurnTests
{
    private const string NdHasIt = "The ND window is still using the KCCU: try again when it is done";

    private sealed class Rig
    {
        public readonly List<string> Sent = new();
        public readonly A350NdInput Nd;
        public readonly A350MfdInput Mfd;
        public readonly A350MailboxInput Mailbox;

        /// <summary>The next click waits for this, when set.</summary>
        public TaskCompletionSource? Hold;

        public Rig()
        {
            var turn = new A350KccuTurn();
            Task<A350ScreenReading?> Read(A350Screen screen) =>
                Task.FromResult<A350ScreenReading?>(A350NdInputTests.Shown(screen, A350Unit.InnerLeft, 0));
            async Task<string> Click()
            {
                if (Hold != null) await Hold.Task.WaitAsync(TimeSpan.FromSeconds(3));   // a turn that lets a second one in fails, never hangs
                Sent.Add("click");
                return "ok";
            }
            Nd = new A350NdInput(Sent.Add, (_, _) => Task.CompletedTask, Read,
                _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()),
                (_, _, _, _) => Click(), (_, _, _, _, _, _) => Click(), turn);
            Mfd = new A350MfdInput(Sent.Add, (_, _) => Task.CompletedTask, async (_, _, _, _) => await Click() == "ok", null, turn);
            Mailbox = new A350MailboxInput(Sent.Add, (_, _) => Task.CompletedTask, Read, (_, _, _) => Click(),
                _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()), turn);
        }
    }

    [Fact]
    public async Task While_one_window_has_the_kccu_the_others_press_nothing_and_say_whose_it_is()
    {
        var rig = new Rig();
        using (rig.Nd.Hold())
        {
            Assert.Equal(MfdAction.HeldElsewhere, await rig.Mfd.ActAsync(0, 10, 20, "FL350"));
            Assert.Equal(NdHasIt, rig.Mfd.LastRefusal);
            Assert.Equal(NdHasIt, rig.Mfd.HeldElsewhere);
            Assert.Equal(MfdAction.HeldElsewhere, await rig.Mailbox.ActAsync(10, 20));
            Assert.Equal(NdHasIt, rig.Mailbox.LastRefusal);
            Assert.Null(rig.Mfd.Hold());
            Assert.Empty(rig.Sent);
            Assert.False(rig.Mfd.Busy);   // its own action is not what holds it back
        }
        Assert.Null(rig.Mfd.HeldElsewhere);
        Assert.Equal(MfdAction.Done, await rig.Mfd.ActAsync(0, 10, 20, null));
        Assert.Equal(MfdAction.Done, await rig.Mailbox.ActAsync(10, 20));
    }

    // The window that has it goes on: a run's clicks are its own, and the turn is kept between them.
    [Fact]
    public async Task The_window_that_has_it_goes_on_and_keeps_it_between_its_actions()
    {
        var rig = new Rig();
        using (rig.Nd.Hold())
        {
            Assert.Equal(MfdAction.Done, await rig.Nd.ActAsync(0, 10, 20, null));
            Assert.Equal(NdHasIt, rig.Mfd.HeldElsewhere);
            Assert.Equal(MfdAction.Done, await rig.Nd.DragAsync(0, 10, 20, 30, 40));
            Assert.Equal(NdHasIt, rig.Mfd.HeldElsewhere);
        }
        Assert.Null(rig.Mfd.HeldElsewhere);
    }

    [Fact]
    public async Task A_single_action_holds_the_others_back_until_it_is_done()
    {
        var rig = new Rig { Hold = new TaskCompletionSource() };
        var acting = rig.Mfd.ActAsync(0, 10, 20, "FL");
        Assert.Equal(MfdAction.HeldElsewhere, await rig.Nd.ActAsync(0, 10, 20, null));
        Assert.Equal("The MFD window is still using the KCCU: try again when it is done", rig.Nd.Said);
        Assert.Equal(MfdAction.HeldElsewhere, await rig.Nd.DragAsync(0, 10, 20, 30, 40));
        Assert.Equal(MfdAction.Busy, await rig.Mfd.ActAsync(0, 10, 20, null));   // its own second press
        Assert.Null(rig.Mfd.Hold());   // no run begins inside an action
        rig.Hold.SetResult();
        Assert.Equal(MfdAction.Done, await acting);
        Assert.Equal(MfdAction.Done, await rig.Nd.ActAsync(0, 10, 20, null));
    }

    [Fact]
    public void Letting_go_twice_lets_go_once()
    {
        var rig = new Rig();
        var first = rig.Nd.Hold()!;
        first.Dispose();
        var second = rig.Nd.Hold()!;
        first.Dispose();
        Assert.Equal(NdHasIt, rig.Mfd.HeldElsewhere);
        second.Dispose();
        Assert.Null(rig.Mfd.HeldElsewhere);
    }

    // The aircraft's own windows get inputs that share the turn.
    [Fact]
    public void The_three_windows_inputs_share_the_definitions_turn()
    {
        var def = new IniBuildsA350Definition();
        var sim = new SimConnectManager(IntPtr.Zero);
        var nd = def.NewNdInput(sim);
        var mfd = def.NewMfdInput(sim);
        var mailbox = def.NewMailboxInput(sim);
        using (nd.Hold()) Assert.Equal(NdHasIt, mfd.HeldElsewhere);
        using (mfd.Hold()) Assert.NotNull(nd.HeldElsewhere);
        using (mfd.Hold()) Assert.NotNull(mailbox.HeldElsewhere);
        string Source(string file) => File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft", file));
        Assert.Contains("NewNdInput(simConnect)", Source("IniBuildsA350Definition.DisplayWindows.cs"));
        Assert.DoesNotContain("new A350.Display.A350NdInput(", Source("IniBuildsA350Definition.DisplayWindows.cs"));
    }
}
