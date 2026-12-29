using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>What the RMP window says as a frequency is typed (review 2026-11-04, forms W2).</summary>
public class A350RmpWindowTypingTests
{
    /// <summary>A window showing the VHF page, whose radios take what is typed.</summary>
    private static A350RmpWindow OnVhf(SpeechCapture speech)
    {
        var page = A350Fixtures.Capture("v2_rmp1_vhf.json");
        var window = new A350RmpWindow(_ => page, _ => Task.FromResult<A350DrawCapture?>(page), _ => false, _ => { }, speech);
        typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, new object[] { new Message(), Keys.F5 });
        return window;
    }

    // The window takes each digit in ProcessCmdKey, so no character reaches the screen reader to echo: "1 2 1 . 5" typed into
    // VHF said nothing until Enter. The window says each one, as its squawk entry does.
    [Fact]
    public void Each_character_typed_into_a_frequency_is_said()
    {
        var speech = new SpeechCapture();
        using var window = OnVhf(speech);
        foreach (char c in "121.5")
            window.TypeCharacter(c);
        Assert.Equal(new[] { "1", "2", "1", "point", "5" }, speech.Interrupts);
    }

    // Whole-branch review (2026-11-13): a page key's read-back took the RMP from the side box when it ran, after the keys were
    // sent. With another RMP picked meanwhile, the key went to RMP 1 and RMP 2's screen was read as what it changed. The
    // read-back is of the RMP the key went to, and with another picked it reads nothing.
    [Fact]
    public async Task A_page_keys_read_back_is_of_the_rmp_the_key_went_to()
    {
        var drawn = new List<int>();
        var sent = new List<string>();
        using var window = new A350RmpWindow(_ => null, rmp => { lock (drawn) drawn.Add(rmp); return Task.FromResult<A350DrawCapture?>(null); },
            _ => false, rpn => { lock (sent) sent.Add(rpn); }, new SpeechCapture());
        var processKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        processKey.Invoke(window, new object[] { new Message(), Keys.Alt | Keys.N });
        window.SideBox.SelectedIndex = 1;   // another RMP, before the read-back runs
        // A second page key, on the RMP now picked. Since the sim checks of 2026-11-26 each read-back waits detached, and this newer
        // key supersedes the first key's wait (the guard on the RMP picked alone is A350RmpWindowWaitTests'
        // Another_rmp_picked_during_the_wait_draws_and_says_nothing). Every draw that follows is the second key's, of its own RMP.
        processKey.Invoke(window, new object[] { new Message(), Keys.Alt | Keys.V });
        await Until(() => { lock (sent) return sent.Contains(A350Rmp.Press(2, "VHF")); });
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "NAV"), A350Rmp.Press(2, "VHF") }, sent);
        await Until(() => { lock (drawn) return drawn.Count > 0; });   // read-backs do draw
        lock (drawn) Assert.All(drawn, rmp => Assert.Equal(2, rmp));   // never RMP 2's screen as what RMP 1's key changed, nor 1's
    }

    // Deferred 14: a panel or Surroundings tune empties an RMP's entry with its CLR presses; told so, the window drops its record of
    // what it had typed there, pressing nothing, and an entry on another RMP stays.
    [Fact]
    public void A_tune_elsewhere_drops_the_entry_typed_on_that_rmp()
    {
        var speech = new SpeechCapture();
        using var window = OnVhf(speech);
        var processKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (char c in "272")
            window.TypeCharacter(c);
        window.EntryClearedOn(2);   // another RMP: the entry on RMP 1 stays
        processKey.Invoke(window, new object[] { new Message(), Keys.Back });
        Assert.Equal("Entry 27", speech.Interrupts[^1]);
        window.EntryClearedOn(1);
        processKey.Invoke(window, new object[] { new Message(), Keys.Back });
        Assert.Equal("Entry empty", speech.Interrupts[^1]);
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
