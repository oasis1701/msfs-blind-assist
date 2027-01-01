using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The MFD window's Alt+N is the KCCU's NOTEPAD key: it opens the notepad over the scratchpad's row, and the same key closes it.
/// Nothing said which of the two a press did, so a slip of the key left the notepad open unnoticed, and what was typed next went
/// into it (the owner's landing at KMIA, 2026-12-21: a typed BTV exit distance). The window now says "Notepad open" or "Notepad
/// closed" after the key (the owner, 2026-12-22: "Yes, say it"), read back from the display, never the state the key should have
/// produced. The MFD here is the first officer's as captured live 2026-12-22 (parked at TJSJ): DATA/STATUS with the notepad open
/// and closed; the key shows on the display within 0.7 s. Every wait is no time and every draw is at once, so a press runs to its
/// end before the test's next line.
/// </summary>
public class A350MfdNotepadKeyTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly MethodInfo ProcessKey = typeof(A350MfdWindow).GetMethod("ProcessCmdKey", Hidden)!;

    private const string OpenPage = "v2_mfd_fo_notepad_empty", ClosedPage = "v2_mfd_fo_notepad_closed";

    /// <summary>An MFD whose NOTEPAD key opens and closes its notepad, with the window on it.</summary>
    private sealed class Mfd : IDisposable
    {
        /// <summary>The notepad as the aircraft has it, and as its display draws it.</summary>
        public bool Open, Shown;

        /// <summary>The draws after a key that still show the page as it was before it.</summary>
        public int Lag;

        /// <summary>Whether the aircraft takes the key (a KCCU with no power takes none).</summary>
        public bool TakesKey = true;

        /// <summary>The draws that fail from now on (a torn reading: no capture); -1 every one.</summary>
        public int FailingDraws;

        /// <summary>Holds an action of the MFD's input open while set before <see cref="Act"/>: the input stays busy.</summary>
        public readonly TaskCompletionSource<bool> Click = new();

        public int Draws;
        public readonly List<string> Sent = new();
        public readonly SpeechCapture Speech = new();
        public readonly A350MfdInput Input;
        public readonly A350MfdWindow Window;
        private int _lagLeft;

        public Mfd(bool open = false)
        {
            Open = Shown = open;
            Input = new A350MfdInput(rpn =>
                {
                    Sent.Add(rpn);
                    if (!TakesKey || !rpn.StartsWith("1 ", StringComparison.Ordinal) || !rpn.EndsWith("_NOTEPAD)", StringComparison.Ordinal)) return;
                    Open = !Open;
                    _lagLeft = Lag;
                },
                (_, _) => Task.CompletedTask, (_, _, _, _) => Click.Task);
            Window = new A350MfdWindow(_ => Page(), _ => Task.FromResult(Draw()), _ => false, Input, Speech) { Wait = _ => Task.CompletedTask };
        }

        private A350DrawCapture Page() => A350MfdFixtures.Own(Shown ? OpenPage : ClosedPage, side: 1);

        private A350DrawCapture? Draw()
        {
            Draws++;
            if (_lagLeft > 0) _lagLeft--;
            else Shown = Open;
            if (FailingDraws == 0) return Page();
            if (FailingDraws > 0) FailingDraws--;
            return null;
        }

        /// <summary>The NOTEPAD keys sent to the KCCU.</summary>
        public List<string> NotepadKeys() => Sent.Where(s => s.EndsWith("_NOTEPAD)", StringComparison.Ordinal)).ToList();

        /// <summary>What the window said of the notepad after its key (the message a closing notepad uncovers, said after it, aside).</summary>
        public List<string> Said() => Speech.All.Where(s => s is A350MfdWindow.NotepadOpenSaid or A350MfdWindow.NotepadClosedSaid).ToList();

        public bool AltN() => (bool)ProcessKey.Invoke(Window, new object[] { new Message(), Keys.Alt | Keys.N })!;

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public void Alt_N_says_the_notepad_open_once_the_display_shows_it()
    {
        using var mfd = new Mfd();
        Assert.True(mfd.AltN());
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_NOTEPAD)" }, mfd.NotepadKeys());
        Assert.Equal(new[] { "Notepad open" }, mfd.Said());
        Assert.DoesNotContain("Notepad open", mfd.Speech.Interrupts);   // after the key, as a page key's title: it cuts nothing off
    }

    [Fact]
    public void Alt_N_on_an_open_notepad_says_it_closed()
    {
        using var mfd = new Mfd(open: true);
        Assert.True(mfd.AltN());
        Assert.Equal(new[] { "Notepad closed" }, mfd.Said());
        Assert.True(mfd.AltN());
        Assert.Equal(new[] { "Notepad closed", "Notepad open" }, mfd.Said());
        Assert.Equal(2, mfd.NotepadKeys().Count);
    }

    // The page holds an FMS message (D-ATIS RECEIVED) in the scratchpad, which the open notepad covers. Closing the notepad shows
    // it again: the window says "Notepad closed", then the message, as it says any message that shows again (heard live
    // 2026-12-22; the owner, 2026-11-25: no change to how a message is said when it resurfaces). Opening says the state alone.
    [Fact]
    public void Closing_the_notepad_says_it_closed_then_the_message_it_uncovers()
    {
        using var mfd = new Mfd();
        mfd.AltN();
        Assert.Equal(new[] { "Notepad open" }, mfd.Speech.All);
        mfd.AltN();
        Assert.Equal(new[] { "Notepad open", "Notepad closed", "D-ATIS RECEIVED" }, mfd.Speech.All);
    }

    // The window's list follows: the page read again after the key holds the notepad's lines.
    [Fact]
    public void The_list_shows_the_notepad_after_the_key()
    {
        using var mfd = new Mfd();
        mfd.AltN();
        var rows = mfd.Window.DisplayList.Items.Cast<object>().Select(o => o.ToString()!).ToList();
        Assert.Contains(rows, r => r.StartsWith("Notepad: empty", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, r => r.StartsWith("CLEAR INFO", StringComparison.Ordinal));
    }

    // The display shows a key a moment after it (within 0.7 s, live 2026-12-22): a read taken before that still shows the page as
    // it was, and saying that would name the wrong state.
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void The_read_back_waits_for_the_display_to_show_the_key(int lag)
    {
        using var mfd = new Mfd { Lag = lag };
        mfd.AltN();
        Assert.Equal(new[] { "Notepad open" }, mfd.Said());
    }

    // A key the aircraft did not take (a KCCU with no power) leaves the notepad as it was: the window says what the display still
    // shows, once its reads have run out, never what the key should have done. The reads are a few, not a loop without end.
    [Fact]
    public void A_key_the_aircraft_did_not_take_says_what_the_display_still_shows()
    {
        using var mfd = new Mfd { TakesKey = false };
        mfd.AltN();
        Assert.Equal(new[] { "Notepad closed" }, mfd.Said());
        Assert.InRange(mfd.Draws, 3, 12);
    }

    // No capture at all (the display reader has none): the key is pressed all the same, and nothing is said of a state nobody read.
    [Fact]
    public void With_no_draw_to_read_the_key_is_pressed_and_nothing_is_said()
    {
        using var mfd = new Mfd { FailingDraws = -1 };
        Assert.True(mfd.AltN());
        Assert.Single(mfd.NotepadKeys());
        Assert.Empty(mfd.Said());
    }

    // The draw before the key failed (a torn reading), so there is no state to see a change from: the first read after the key is no
    // answer yet (it may still show the page as it was), the read after the usual wait of a key is.
    [Fact]
    public void With_no_read_before_the_key_the_state_is_taken_after_the_usual_wait()
    {
        using var mfd = new Mfd { FailingDraws = 1, Lag = 1 };
        mfd.AltN();
        Assert.Equal(new[] { "Notepad open" }, mfd.Said());
    }

    // Two presses in a row (the second while the first still waits for the display): one sentence, for the state they left.
    [Fact]
    public void A_second_press_during_the_wait_says_one_state_the_one_left()
    {
        using var mfd = new Mfd();
        bool again = false;
        mfd.Window.Wait = _ =>
        {
            if (!again)
            {
                again = true;
                mfd.AltN();
            }
            return Task.CompletedTask;
        };
        mfd.AltN();
        Assert.Equal(2, mfd.NotepadKeys().Count);
        Assert.Equal(new[] { "Notepad closed" }, mfd.Said());
    }

    // While a line's action runs (its clicks and typed keys on their way) no page key is pressed, the notepad's neither.
    [Fact]
    public void While_the_input_is_busy_the_key_is_not_pressed_and_nothing_is_said()
    {
        using var mfd = new Mfd();
        _ = mfd.Input.ActAsync(0, 10, 20, null);
        Assert.True(mfd.Input.Busy);
        Assert.True(mfd.AltN());
        Assert.Empty(mfd.NotepadKeys());
        Assert.Empty(mfd.Said());
        Assert.Equal(0, mfd.Draws);
    }
}
