using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The MFD window's runs of several presses (review of PR 392): "Go to MFD page" and a long list's paging keep the side they began on,
/// stop at a click that was not made or once the window is closed, and nothing else of the window is pressed among their keys; nor
/// is anything while another window has the KCCU [A350-54].
/// </summary>
public class A350MfdWindowRunTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class Rig : IDisposable
    {
        public readonly A350MfdWindow Window;
        public readonly A350MfdInput Input;
        public readonly A350NdInput Nd;
        public readonly SpeechCapture Speech = new();
        public readonly List<string> Sent = new();
        public readonly List<(int Side, float X, float Y)> Clicks = new();
        public Func<int, A350DrawCapture?> Draw = side => A350MfdFixtures.Own("v2_mfd_active_init", side);

        /// <summary>What happens at each wait of the window, by its number.</summary>
        public Action<int>? AtWait;
        public int Waits;

        /// <summary>A click at this point waits for ever.</summary>
        public (float X, float Y)? Stuck;

        public Rig()
        {
            var turn = new A350KccuTurn();
            Input = new A350MfdInput(Sent.Add, (_, _) => Task.CompletedTask, (side, x, y, _) =>
            {
                Clicks.Add((side, x, y));
                return Stuck == (x, y) ? new TaskCompletionSource<bool>().Task : Task.FromResult(true);
            }, null, turn);
            Nd = new A350NdInput(Sent.Add, null, turn);
            Window = new A350MfdWindow(side => Draw(side), side => Task.FromResult(Draw(side)), _ => false, Input, Speech)
            {
                Wait = _ => { AtWait?.Invoke(Waits++); return Task.CompletedTask; },
            };
        }

        public Task Run(string method, params object[] args) => (Task)typeof(A350MfdWindow).GetMethod(method, Hidden)!.Invoke(Window, args)!;

        public Task GoTo(string label) => Run("GoToAsync", A350MfdPages.All.Single(p => p.Label == label));

        public void Press(Keys keys)
        {
            Window.ActiveControl = Window.DisplayList;
            typeof(A350MfdWindow).GetMethod("ProcessCmdKey", Hidden)!.Invoke(Window, new object[] { new Message(), keys });
        }

        /// <summary>The list on a line Enter clicks.</summary>
        public async Task SelectPressable()
        {
            await Run("RefreshAsync", true);
            var listed = A350MfdWindow.PageLines(Draw(0), false).Listed;
            Window.DisplayList.SelectedIndex = listed.ToList().FindIndex(l => l.Kind == "button" && A350MfdWindow.Acts(l));
            Assert.True(Window.DisplayList.SelectedIndex >= 0, "the fixture shows a key to press");
        }

        /// <summary>Key presses but for the cursor key a click moves first.</summary>
        public int Pressed(string key) => Sent.Count(s => s == $"1 (>L:INI_MCDU1_{key})");

        public SideBox Side => new(Window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Side"));
        public sealed record SideBox(ComboBox Box);

        public void Dispose() => Window.Dispose();
    }

    private const string Connect = "ATC COM: CONNECT";
    private static IEnumerable<(int, float, float)> ClicksOf(string label, int side) =>
        A350MfdPages.All.Single(p => p.Label == label).MenuClicks.Select(c => (side, (float)c.X, (float)c.Y));

    [Fact]
    public async Task Go_to_page_clicks_its_menus_in_turn()
    {
        using var rig = new Rig();
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
    }

    // Side was read again for every click, 700 ms apart: the rest of a run went to the other pilot's MFD.
    [Fact]
    public async Task Go_to_page_stays_on_the_side_it_began_on()
    {
        using var rig = new Rig();
        rig.AtWait = n => { if (n == 0) rig.Side.Box.SelectedIndex = 1; };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
    }

    [Fact]
    public async Task Go_to_page_stops_once_the_window_is_closed()
    {
        var rig = new Rig();
        rig.AtWait = n => { if (n == 0) rig.Window.Dispose(); };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0).Take(1), rig.Clicks);
    }

    // A click that comes back Busy was never made: the next one would land on the page, where no list is open.
    [Fact]
    public async Task Go_to_page_stops_and_says_so_at_a_click_that_was_not_made()
    {
        using var rig = new Rig { Stuck = (1, 2) };
        rig.AtWait = n => { if (n == 0) _ = rig.Input.ActAsync(0, 1, 2, null); };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0).Take(1).Append((0, 1f, 2f)), rig.Clicks);
        Assert.Equal("The MFD is still busy with the last entry; choose the page again", rig.Speech.Interrupts[^1]);
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Alt | Keys.E)]
    [InlineData(Keys.PageDown)]
    [InlineData(Keys.Control | Keys.Down)]
    public async Task Nothing_else_is_pressed_among_go_to_pages_clicks(Keys keys)
    {
        using var rig = new Rig();
        await rig.SelectPressable();
        bool pressed = false;
        rig.AtWait = _ =>
        {
            if (pressed || rig.Clicks.Count != 1) return;
            pressed = true;
            rig.Press(keys);
        };
        await rig.GoTo(Connect);
        Assert.True(pressed, "the run waits after its first click");
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
        Assert.Contains(A350MfdWindow.StillBusy, rig.Speech.Interrupts);
        Assert.Equal(0, rig.Pressed("PERF") + rig.Pressed("DOWN") + rig.Pressed("SCROLL_DOWN"));
    }

    /// <summary>A long list at its top until nine DOWNs have moved it to its end.</summary>
    private static Rig OnLongList()
    {
        var rig = new Rig();
        rig.Draw = _ => rig.Pressed("DOWN") >= 9 ? A350MfdListTests.LongList(427, 8) : A350MfdListTests.LongList(399);
        return rig;
    }

    [Fact]
    public async Task Page_down_pages_a_long_list_by_a_screen()
    {
        using var rig = OnLongList();
        await rig.Run("PageAsync", true);
        Assert.Equal(9, rig.Pressed("DOWN"));
    }

    // One page takes about six seconds with nothing said: a second Page Down ran a second paging from a half-moved list, and Enter
    // closed the list, the remaining keys going to the page.
    [Theory]
    [InlineData(Keys.PageDown)]
    [InlineData(Keys.PageUp)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Alt | Keys.F)]
    [InlineData(Keys.Back)]
    public async Task A_key_pressed_while_a_list_pages_presses_nothing_and_says_so(Keys keys)
    {
        using var rig = OnLongList();
        await rig.Run("RefreshAsync", true);
        if (rig.Window.DisplayList.Items.Count > 0) rig.Window.DisplayList.SelectedIndex = 0;
        rig.AtWait = n => { if (n == 2) rig.Press(keys); };
        await rig.Run("PageAsync", true);
        Assert.Equal(9, rig.Pressed("DOWN"));
        Assert.Equal(0, rig.Pressed("UP") + rig.Pressed("FPLAN") + rig.Pressed("CLR"));
        Assert.Empty(rig.Clicks);
        Assert.Contains(rig.Speech.Interrupts, s => s == A350MfdWindow.StillBusy || s == "The MFD is still busy with the last entry; press the key again");
    }

    [Fact]
    public async Task Paging_stops_once_the_window_is_closed()
    {
        var rig = OnLongList();
        rig.AtWait = n => { if (n == 2) rig.Window.Dispose(); };
        await rig.Run("PageAsync", true);
        Assert.Equal(3, rig.Pressed("DOWN"));
    }

    // With no list open a page key is one press, as before: two in a row scroll twice.
    [Fact]
    public async Task With_no_list_open_each_page_key_scrolls_the_page()
    {
        using var rig = new Rig();
        var first = rig.Run("PageAsync", true);
        var second = rig.Run("PageAsync", true);
        await Task.WhenAll(first, second);
        Assert.Equal(2, rig.Pressed("SCROLL_DOWN"));
        Assert.Equal(new[] { "Next page", "Next page" }, rig.Speech.All.Where(s => s == "Next page"));
    }

    [Fact]
    public async Task While_another_window_has_the_kccu_nothing_is_pressed_and_the_window_says_whose_it_is()
    {
        using var rig = new Rig();
        await rig.SelectPressable();
        const string held = "The ND window is still using the KCCU: try again when it is done";
        using (rig.Nd.Hold())
        {
            int said = 0;
            foreach (var act in new Func<Task>[]
            {
                () => rig.Run("ActivateAsync"), () => rig.Run("PageAsync", true), () => rig.GoTo(Connect), () => rig.GoTo("ACTIVE: PERF"),
                () => { rig.Press(Keys.Alt | Keys.F); return Task.CompletedTask; }, () => { rig.Press(Keys.Alt | Keys.N); return Task.CompletedTask; },
                () => { rig.Press(Keys.Control | Keys.Down); return Task.CompletedTask; }, () => { rig.Window.PressPage("PERF"); return Task.CompletedTask; },
                () => rig.Run("ClearKeyAsync", false),
            })
            {
                await act();
                Assert.Equal(++said, rig.Speech.Interrupts.Count(s => s == held));
            }
        }
        Assert.Empty(rig.Sent);
        Assert.Empty(rig.Clicks);
        Assert.DoesNotContain("Next page", rig.Speech.All);
    }
}
