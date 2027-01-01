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

    // Review 2026-12-26: every character is a press of its own, so a digit the aircraft never took ended only itself: the later digits and
    // the line's key still went, and loaded a frequency short of it. What was typed after it is not sent, it is said, and the next
    // character starts a fresh entry.
    [Fact]
    public async Task A_key_not_taken_ends_the_whole_entry_and_says_so()
    {
        using var broken = await Broken();
        broken.Window.TypeCharacter('1');
        var fresh = A350RmpEntry.FreshKeys(1).Append("1").ToArray();
        await Until(() => broken.Sent.Length == fresh.Length);
        Assert.Equal(fresh, broken.Sent);
    }

    // Second review 2026-12-26: the RMP had taken 1, 1, 8 by then, and the window took its entry for empty. Enter loaded 118, Alt+1 swapped
    // on top of it, and Escape left it there. Each clears it first; Enter then loads nothing.
    [Theory]
    [InlineData(Keys.Enter, "LSK1")]
    [InlineData(Keys.Alt | Keys.D1, "ADK1")]
    [InlineData(Keys.Back, null)]
    [InlineData(Keys.None, null)]   // the window closed: it was never shown here, so its close is raised by hand
    public async Task What_a_broken_entry_left_on_the_rmp_is_cleared_before_any_other_key(Keys press, string? then)
    {
        using var broken = await Broken();
        if (press == Keys.None)
            typeof(A350RmpWindow).GetMethod("OnFormClosed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(broken.Window, new object[] { new FormClosedEventArgs(CloseReason.UserClosing) });
        else
            broken.Press(press);
        var keys = Enumerable.Repeat("CLR", A350RmpEntry.ClearPresses).Concat(then == null ? Array.Empty<string>() : new[] { then }).ToArray();
        await Until(() => broken.Sent.Length >= keys.Length);
        Assert.Equal(keys, broken.Sent);
    }

    // Second review 2026-12-26: a pilot typing on past the lost key cut the sentence off with the next digit's echo, and those digits
    // became an entry of their own. They are the ended entry's until a pause.
    [Fact]
    public async Task Digits_typed_on_past_a_lost_key_neither_cut_the_sentence_off_nor_start_an_entry()
    {
        using var broken = await Broken(pause: false);
        int said = broken.Speech.All.Count;
        broken.Now += 600;
        broken.Window.TypeCharacter('0');
        broken.Now += 600;
        broken.Window.TypeCharacter('5');
        Assert.Equal(said, broken.Speech.All.Count);
        Assert.Empty(broken.Sent);
        broken.Now += A350RmpWindow.TypingOnMs;
        broken.Window.TypeCharacter('1');
        Assert.Equal("1", broken.Speech.All[^1]);
    }

    // The aircraft's software stopped (2026-12-26): HF pressed with nothing typed said "the entry was not finished. Type it again.", and
    // eight CLR presses went ahead of the next key.
    [Fact]
    public async Task A_page_key_not_taken_with_nothing_typed_speaks_of_no_entry_and_clears_none()
    {
        var page = A350Fixtures.Capture("v2_rmp1_vhf.json");
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = new A350RmpWindow(_ => page, _ => Task.FromResult<A350DrawCapture?>(page), _ => false,
            rpn => { lock (sent) sent.Add(rpn); }, speech, keyTaken: (_, _) => Task.FromResult<bool?>(false)) { Delay = _ => Task.CompletedTask };
        var processKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        processKey.Invoke(window, new object[] { new Message(), Keys.F5 });
        processKey.Invoke(window, new object[] { new Message(), Keys.Alt | Keys.N });
        await Until(() => speech.All.Count > 0);
        Assert.Equal(new[] { A350Rmp.KeyNotTakenSaid }, speech.All);
        processKey.Invoke(window, new object[] { new Message(), Keys.Alt | Keys.V });
        await Until(() => { lock (sent) return sent.Count > 1; });
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "NAV"), A350Rmp.Press(1, "VHF") }, sent);
    }

    /// <summary>A window whose entry 118705 was ended by its 7: not taken, said once, nothing sent behind it.</summary>
    private static async Task<BrokenEntry> Broken(bool pause = true)
    {
        var broken = new BrokenEntry();
        broken.Press(Keys.F5);
        foreach (char c in "118705")
            broken.Window.TypeCharacter(c);
        broken.Press(Keys.Enter);
        await Until(() => broken.Sent is { Length: > 0 } sent && sent[^1] == "7");
        broken.Seven.SetResult(false);
        await Until(() => broken.Speech.All.Contains(A350Rmp.KeysNotTakenSaid));
        Assert.Equal("7", broken.Sent[^1]);   // neither 0 and 5 nor the line's key
        Assert.Single(broken.Speech.All, A350Rmp.KeysNotTakenSaid);
        broken.Clear();
        if (pause) broken.Now += A350RmpWindow.TypingOnMs;
        return broken;
    }

    private sealed class BrokenEntry : IDisposable
    {
        private static readonly string[] Names = Enumerable.Range(0, 10).Select(d => d.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Concat(new[] { "CLR", "LSK1", "ADK1" }).ToArray();

        private readonly List<string> _sent = new();
        public long Now;
        public readonly TaskCompletionSource<bool?> Seven = new();
        public readonly SpeechCapture Speech = new();
        public readonly A350RmpWindow Window;

        public BrokenEntry()
        {
            var page = A350Fixtures.Capture("v2_rmp1_vhf.json");
            Window = new A350RmpWindow(_ => page, _ => Task.FromResult<A350DrawCapture?>(page), _ => false,
                rpn => { lock (_sent) _sent.Add(Names.FirstOrDefault(k => A350Rmp.Press(1, k) == rpn) ?? rpn); }, Speech,
                keyTaken: (_, key) => key == "7" ? Seven.Task : Task.FromResult<bool?>(true))
                { Delay = _ => Task.CompletedTask, Clock = () => Now };
        }

        /// <summary>The keys sent since the last <see cref="Clear"/>.</summary>
        public string[] Sent { get { lock (_sent) return _sent.ToArray(); } }

        public void Clear() { lock (_sent) _sent.Clear(); }

        public void Press(Keys key) =>
            typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(Window, new object[] { new Message(), key });

        public void Dispose() => Window.Dispose();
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
