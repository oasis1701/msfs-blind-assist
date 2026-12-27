using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The RMP window's keys without a hotkey to remember (the owner, 2026-11-27): a button for each page key, LOAD, MSG CLR
/// and IDENT, a Squawk box, and Page Up and Page Down for the RMP's arrows, as in the MFD window. A control on a form never shown is
/// not Visible, so a click is raised through OnClick (reflection), as the pilot's click raises it.</summary>
public class A350RmpWindowControlsTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly MethodInfo ProcessKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", Hidden)!;

    private static A350RmpWindow Build(List<string> sent, SpeechCapture? speech = null, Func<int?>? transponder = null) =>
        new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false, rpn => { lock (sent) sent.Add(rpn); }, speech ?? new SpeechCapture(),
            squawkNow: transponder);

    private static bool Press(A350RmpWindow window, Keys keys) => (bool)ProcessKey.Invoke(window, new object[] { new Message(), keys })!;

    private static void Click(Control control) => typeof(Control).GetMethod("OnClick", Hidden)!.Invoke(control, new object[] { EventArgs.Empty });

    private static void Enter(TextBox box) => typeof(Control).GetMethod("OnKeyDown", Hidden)!.Invoke(box, new object[] { new KeyEventArgs(Keys.Enter) });

    [Fact]
    public void The_buttons_are_the_page_keys_in_the_panels_order_then_load_msg_clr_ident_and_stby_rad_nav()
    {
        using var window = Build(new List<string>());
        Assert.Equal(new[] { "&VHF", "&HF", "TE&L", "S&QWK", "MEN&U", "&NAV", "L&OAD", "MSG &CLR", "&IDENT", "STBY &RAD NAV" },
            window.KeyButtons.Select(b => b.Text));
        // The panel's own order of its page keys.
        Assert.Equal(A350Rmp.Pages, window.KeyButtons.Take(6).Select(b => b.Text.Replace("&", "")));
    }

    // The owner, 2026-11-27: no button for the RMP's arrows; Page Up and Page Down press them, as in the MFD window.
    [Fact]
    public async Task The_arrows_have_no_button_page_up_and_page_down_press_them()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        Assert.DoesNotContain(window.KeyButtons, b => b.Text.Contains("arrow", StringComparison.OrdinalIgnoreCase)
            || b.Text.Replace("&", "") is "UP" or "DOWN" or "Up" or "Down");
        Assert.True(Press(window, Keys.PageUp));   // handled: the list never pages itself
        await Until(() => { lock (sent) return sent.Count == 1; });
        Assert.True(Press(window, Keys.PageDown));
        await Until(() => { lock (sent) return sent.Count == 2; });
        lock (sent) Assert.Equal(new[] { A350Rmp.Press(1, "UP"), A350Rmp.Press(1, "DOWN") }, sent);
    }

    [Fact]
    public async Task Page_up_reads_back_as_the_arrow_it_presses()
    {
        var speech = new SpeechCapture();
        var empty = new A350DrawCapture("RMP", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);
        long now = 0;
        using var window = new A350RmpWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(empty), _ => false, _ => { }, speech)
        {
            Clock = () => Interlocked.Read(ref now),
            Delay = async ms => { await Task.Delay(1); Interlocked.Add(ref now, ms); },
        };
        Press(window, Keys.PageUp);   // the first read shows the screen for the first time
        await Until(() => { lock (speech.All) return speech.All.Count >= 1; });
        int before; lock (speech.All) before = speech.All.Count;
        Press(window, Keys.PageDown);
        await Until(() => { lock (speech.All) return speech.All.Count > before; });
        lock (speech.All) Assert.Equal("Down arrow: screen unchanged", speech.All[before]);
    }

    [Fact]
    public async Task A_button_presses_the_key_its_hotkey_presses()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        var expected = new List<string>();
        foreach (var (text, key) in new[]
        {
            ("&VHF", "VHF"), ("&HF", "HF"), ("TE&L", "TEL"), ("S&QWK", "SQWK"), ("MEN&U", "MENU"), ("&NAV", "NAV"),
            ("L&OAD", "LOAD"), ("MSG &CLR", "MSG_CLR"),
        })
        {
            Click(window.KeyButtons.Single(b => b.Text == text));
            expected.Add(A350Rmp.Press(1, key));
            await Until(() => { lock (sent) return sent.Count == expected.Count; });
        }
        lock (sent) Assert.Equal(expected, sent);
    }

    [Fact]
    public async Task The_ident_button_presses_the_sqwk_page_then_its_ident_key()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        window.SideBox.SelectedIndex = 1;   // a button goes to the RMP shown, as a hotkey does
        Click(window.KeyButtons.Single(b => b.Text == "&IDENT"));
        await Until(() => { lock (sent) return sent.Count == 2; });
        lock (sent) Assert.Equal(A350Rmp.IdentKeys.Select(k => A350Rmp.Press(2, k)), sent);
    }

    // The reader says a button's underlined letter as its shortcut ("Alt+V"): it is the letter that presses the same key.
    [Fact]
    public async Task A_buttons_underlined_letter_is_the_hotkey_that_presses_the_same_key()
    {
        // One window, built before the first await: a control built after one, on xUnit's worker thread, installs the Windows Forms
        // synchronization context there, and the next await never resumes (the test host hung on exactly that, 2026-11-27).
        var sent = new List<string>();
        using var window = Build(sent);
        for (int index = 0; index < window.KeyButtons.Count - 1; index++)   // STBY RAD NAV turns its state over: A350RmpWindowStbyRadNavTests
        {
            int keys = index == window.KeyButtons.Count - 2 ? A350Rmp.IdentKeys.Count : 1;   // IDENT is the SQWK page, then its key
            int start; lock (sent) start = sent.Count;
            Click(window.KeyButtons[index]);
            await Until(() => { lock (sent) return sent.Count == start + keys; });
            string text = window.KeyButtons[index].Text;
            char letter = text[text.IndexOf('&') + 1];
            Assert.True(Press(window, Keys.Alt | (Keys)char.ToUpperInvariant(letter)));
            await Until(() => { lock (sent) return sent.Count == start + 2 * keys; });
            lock (sent) Assert.Equal(sent.Skip(start).Take(keys).ToList(), sent.Skip(start + keys).Take(keys).ToList());
        }
    }

    [Fact]
    public void The_squawk_box_sets_the_squawk_on_enter_and_says_it()
    {
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = Build(sent, speech, transponder: () => 0x2000);   // read back at once
        int? told = null;
        window.SquawkSet += bcd => told = bcd;
        Assert.Equal("Squawk", window.SquawkBox.AccessibleName);
        window.SquawkBox.Text = "2000";
        Enter(window.SquawkBox);
        lock (sent) Assert.Equal(new[] { "8192 (>K:XPNDR_SET)" }, sent);   // BCD 0x2000, as Alt+T sets it
        Assert.Equal(8192, told);   // the squawk call-out leaves it to the window
        Assert.Equal("Squawk 2000", speech.Interrupts[^1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("200")]
    [InlineData("2080")]   // 8 is no squawk digit
    [InlineData("20000")]
    [InlineData("12a4")]
    public void The_squawk_box_refuses_what_is_no_squawk_and_says_why(string typed)
    {
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = Build(sent, speech);
        window.SquawkBox.Text = typed;
        Enter(window.SquawkBox);
        lock (sent) Assert.Empty(sent);
        Assert.Equal("A squawk is four digits, 0 to 7.", speech.Interrupts[^1]);
    }

    // Side and list keep their places (the list is still the first control focused); the Squawk box and the buttons follow the list,
    // as the MFD window's scratchpad and page buttons follow its list.
    [Fact]
    public void Tab_goes_from_the_list_to_the_squawk_box_then_the_buttons()
    {
        using var window = Build(new List<string>());
        var keys = window.KeyButtons[0].Parent!;
        Assert.Same(window.DisplayList, window.ActiveControl);
        Assert.True(window.SideBox.TabIndex < window.DisplayList.TabIndex);
        Assert.True(window.DisplayList.TabIndex < window.SquawkBox.TabIndex);
        Assert.True(window.SquawkBox.TabIndex < keys.TabIndex);
        Assert.Equal(Enumerable.Range(0, 10), window.KeyButtons.Select(b => b.TabIndex));
        Assert.All(window.KeyButtons, b => Assert.True(b.TabStop));
    }

    // Alt+T works the same wherever the focus is: its four digits are taken on a button too (they were taken on the list alone,
    // which was the only place the focus could be before the buttons), and the focus stays where it was.
    [Fact]
    public void Alt_T_takes_its_digits_from_a_button_as_from_the_list()
    {
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = Build(sent, speech, transponder: () => 0x4321);   // read back at once
        window.ActiveControl = window.KeyButtons[0];
        Assert.True(Press(window, Keys.Alt | Keys.T));
        Assert.Equal("Squawk: type four digits", speech.Interrupts[^1]);
        Assert.True(Press(window, Keys.D4));
        Assert.True(Press(window, Keys.D9));   // refused: no squawk digit
        Assert.True(Press(window, Keys.D7));
        Assert.True(Press(window, Keys.Back));   // the 7
        foreach (var digit in new[] { Keys.D3, Keys.D2, Keys.D1 })
            Assert.True(Press(window, digit));
        Assert.Same(window.KeyButtons[0], window.ActiveControl);
        lock (sent) Assert.Equal(new[] { "17185 (>K:XPNDR_SET)" }, sent);   // BCD 0x4321
        Assert.Equal("Squawk 4321", speech.Interrupts[^1]);
        Assert.False(Press(window, Keys.D5));   // the entry is over: a digit on a button is no radio input
    }

    // A digit typed on a button or in the Squawk box is not radio input: only the list keys the RMP's keypad.
    [Fact]
    public void A_digit_typed_off_the_list_presses_no_keypad_key()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        window.ActiveControl = window.SquawkBox;
        Assert.False(Press(window, Keys.D2));
        Assert.False(Press(window, Keys.PageUp));
        lock (sent) Assert.Empty(sent);
    }

    // Ctrl+1 to 3 pick the line the digits typed next belong to. From the Squawk box they go on in the list: a frequency typed after a
    // squawk stood in the box, "1466121.025", and VHF 1 kept its old one (OTHH arrival, 2026-12-25).
    [Fact]
    public void A_line_picked_from_the_squawk_box_takes_the_digits_typed_next()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        window.ActiveControl = window.SquawkBox;
        Assert.True(Press(window, Keys.Control | Keys.D1));
        Assert.Same(window.DisplayList, window.ActiveControl);
        Assert.True(Press(window, Keys.D1));
    }

    // From a page button too: "Line 1" was said, the frequency typed next went nowhere, and Enter pressed VHF again (OTHH, 2026-12-26).
    [Fact]
    public void A_line_picked_from_a_button_takes_the_digits_typed_next()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        var keys = window.Controls.OfType<FlowLayoutPanel>().Last();
        window.ActiveControl = keys.Controls[0];
        Assert.IsType<Button>(keys.Controls[0]);
        Assert.True(Press(window, Keys.Control | Keys.D1));
        Assert.Same(window.DisplayList, window.ActiveControl);
        Assert.True(Press(window, Keys.D1));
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
