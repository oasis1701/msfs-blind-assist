using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The keys the RMP panels lost (plan 28, Task 9): the window presses the arrows, LOAD, MSG CLR and the SQWK page.</summary>
public class A350RmpWindowKeysTests
{
    private static readonly System.Reflection.MethodInfo ProcessKey =
        typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private static A350RmpWindow Build(List<string> sent) =>
        new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false, rpn => { lock (sent) sent.Add(rpn); }, new SpeechCapture());

    private static bool Press(A350RmpWindow window, Keys keys) => (bool)ProcessKey.Invoke(window, new object[] { new Message(), keys })!;

    [Fact]
    public async Task The_new_keys_press_the_rmps_own_keys()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        var expected = new List<string>();
        foreach (var (keys, key) in new[]
        {
            (Keys.Control | Keys.Up, "UP"), (Keys.Control | Keys.Down, "DOWN"), (Keys.Alt | Keys.O, "LOAD"),
            (Keys.Alt | Keys.C, "MSG_CLR"), (Keys.Alt | Keys.Q, "SQWK"),
        })
        {
            Assert.True(Press(window, keys));   // handled: Ctrl+Up and Ctrl+Down never reach the list
            expected.Add(A350Rmp.Press(1, key));
            await Until(() => { lock (sent) return sent.Count == expected.Count; });
        }
        lock (sent) Assert.Equal(expected, sent);
        Assert.Equal(5, A350RmpWindow.ScreenKeys.Count);
        // Deferred 15: the SQWK key alone is a page ("SQWK page: screen unchanged"), the others say their own name.
        Assert.Equal(new[] { "SQWK" }, A350RmpWindow.ScreenKeys.Values.Where(v => v.IsPage).Select(v => v.Key));
    }

    // Live 2026-12-26: the last digit of 118.750 and the line's key went 153 ms apart into one slow frame; the aircraft took the line's
    // key first, and the digit began a new entry ("0__.___", NOT VALID). A key goes only once the one before has been taken.
    [Fact]
    public async Task A_key_waits_until_the_aircraft_took_the_one_before()
    {
        var sent = new List<string>();
        bool? taken = false;
        int asked = 0;
        using var window = new A350RmpWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false,
            rpn => { lock (sent) sent.Add(rpn); }, new SpeechCapture(),
            keyTaken: (rmp, key) => { Assert.Equal(1, rmp); asked++; return Task.FromResult(key == "UP" ? taken : true); });
        Press(window, Keys.Control | Keys.Up);
        Press(window, Keys.Control | Keys.Down);
        await Until(() => asked >= 5);
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "UP") }, sent);
        taken = true;
        await Until(() => { lock (sent) return sent.Count == 2; });
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "UP"), A350Rmp.Press(1, "DOWN") }, sent);
    }

    [Fact]
    public async Task A_new_key_goes_to_the_rmp_shown()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        window.SideBox.SelectedIndex = 2;
        Press(window, Keys.Control | Keys.Up);
        await Until(() => { lock (sent) return sent.Contains(A350Rmp.Press(3, "UP")); });
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(3, "UP") }, sent);
    }

    [Fact]
    public void The_side_box_names_the_three_rmps()
    {
        using var window = Build(new List<string>());
        Assert.Equal("Side", window.SideBox.AccessibleName);
        Assert.Equal(new object[] { "Captain", "First officer", "RMP 3" }, window.SideBox.Items.Cast<object>().ToArray());
    }

    // Digits are taken in ProcessCmdKey, but a letter typed on the list reached the list box's own type-ahead and moved the
    // selection (the A380 window sets the same switch).
    [Fact]
    public void A_letter_typed_on_the_list_moves_no_selection()
    {
        using var window = Build(new List<string>());
        Assert.True(window.DisplayList.SuppressTypeAhead);
        var onKeyPress = typeof(ListBox).GetMethod("OnKeyPress", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var e = new KeyPressEventArgs('l');
        onKeyPress.Invoke(window.DisplayList, new object[] { e });
        Assert.True(e.Handled);
    }

    [Fact]
    public async Task The_old_keys_still_work()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        Press(window, Keys.Alt | Keys.V);
        await Until(() => { lock (sent) return sent.Contains(A350Rmp.Press(1, "VHF")); });
        Assert.True(Press(window, Keys.Alt | Keys.T));   // starts a squawk, sends nothing
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "VHF") }, sent);
    }

    [Fact]
    public async Task A_key_that_changes_nothing_says_so_without_the_word_page()
    {
        var speech = new SpeechCapture();
        var empty = new A350DrawCapture("RMP", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);
        // The window's wait for a change on a fake clock (each of its waits moves it on by what it asked for), not 1.5 s of wall clock a key.
        long now = 0;
        using var window = new A350RmpWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(empty), _ => false, _ => { }, speech)
        {
            Clock = () => Interlocked.Read(ref now),
            Delay = async ms => { await Task.Delay(1); Interlocked.Add(ref now, ms); },
        };
        // The first read shows the screen for the first time; each key after it changes nothing.
        Press(window, Keys.Control | Keys.Up);
        await Until(() => { lock (speech.All) return speech.All.Count >= 1; });
        foreach (var (keys, said) in new[]
        {
            (Keys.Control | Keys.Up, "Up arrow: screen unchanged"), (Keys.Control | Keys.Down, "Down arrow: screen unchanged"),
            (Keys.Alt | Keys.O, "LOAD: screen unchanged"), (Keys.Alt | Keys.C, "MSG CLR: screen unchanged"),
            (Keys.Alt | Keys.Q, "SQWK page: screen unchanged"),
        })
        {
            int before; lock (speech.All) before = speech.All.Count;
            Press(window, keys);
            await Until(() => { lock (speech.All) return speech.All.Count > before; });
            lock (speech.All) Assert.Equal(said, speech.All[before]);
        }
    }

    [Fact]
    public void KeyReadBack_names_the_key_not_a_page()
    {
        var lines = new[] { "a", "b" };
        Assert.Equal("LOAD: screen unchanged", A350Rmp.KeyReadBack("LOAD", lines, lines));
        Assert.Equal("b. c", A350Rmp.KeyReadBack("LOAD", new[] { "a" }, new[] { "a", "b", "c" }));
    }

    [Fact]
    public void No_new_key_collides_with_a_page_key()
    {
        foreach (var keys in A350RmpWindow.ScreenKeys.Keys)
            Assert.DoesNotContain(keys & Keys.KeyCode, A350RmpWindow.PageKeys.Keys.Concat(new[] { Keys.T, Keys.I }));
    }

    private static async Task Until(Func<bool> met)
    {
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (!met())
        {
            Assert.True(DateTime.UtcNow < limit, "the window's keys never got that far");
            await Task.Delay(20);
        }
    }
}
