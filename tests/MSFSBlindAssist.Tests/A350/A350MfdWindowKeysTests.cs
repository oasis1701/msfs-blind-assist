using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The MFD window's Alt keys and page buttons are the cockpit's KCCU keys and nothing else [A350-28] (the owner, 2026-11-27, in
/// cruise, CON to KBOS: "the buttons in this window should faithfully represent the buttons that also exist in the real aircraft").
/// The cockpit's own behavior file names every KCCU key (<see cref="A350Kccu.CockpitKeys"/>). The aircraft still takes seven variables
/// the cockpit has no key for (<see cref="A350Kccu.LeftoverKeys"/>): PROG, DATA and MENU show leftover pages, FUEL and REF pages a
/// pilot opens from the menus, AIRPORT the F-PLN, and DIR the page of the cockpit's DIR_TO key. So Alt+G, O, U, L, Y and B are gone, Alt+D
/// presses DIR_TO, and Alt+P opens nothing: a shortcut that clicked through the menus to POSITION/REPORT was built and taken out
/// the same day, at the owner's word. SEC is on Alt+Shift+F, SEC F-PLN's key on the A320, the Fenix and the MD-11. A control on a
/// form never shown is not Visible, so a click is raised through OnClick (reflection), as the pilot's click raises it.
/// </summary>
public class A350MfdWindowKeysTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly MethodInfo ProcessKey = typeof(A350MfdWindow).GetMethod("ProcessCmdKey", Hidden)!;

    private sealed record Rig(A350MfdWindow Window, List<string> Sent, List<(int Side, float X, float Y)> Clicks, SpeechCapture Speech)
    {
        /// <summary>The KCCU keys pressed, without the cursor key a click moves first.</summary>
        public List<string> Keys()
        {
            lock (Sent) return Sent.Where(s => s.StartsWith("1 (>L:INI_MCDU", StringComparison.Ordinal) && !s.EndsWith("_MFD)", StringComparison.Ordinal)).ToList();
        }
    }

    /// <summary>The window on an MFD that takes every click at once: the input's waits and the window's own are no time.</summary>
    private static Rig Build()
    {
        var sent = new List<string>();
        var clicks = new List<(int, float, float)>();
        var speech = new SpeechCapture();
        var input = new A350MfdInput(rpn => { lock (sent) sent.Add(rpn); }, (_, _) => Task.CompletedTask,
            (side, x, y, _) => { lock (clicks) clicks.Add((side, x, y)); return Task.FromResult(true); });
        var window = new A350MfdWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false, input, speech)
        {
            Wait = _ => Task.CompletedTask,
        };
        return new Rig(window, sent, clicks, speech);
    }

    private static bool Press(A350MfdWindow window, Keys keys) => (bool)ProcessKey.Invoke(window, new object[] { new Message(), keys })!;

    private static void Click(Control control) => typeof(Control).GetMethod("OnClick", Hidden)!.Invoke(control, new object[] { EventArgs.Empty });

    private static List<Button> Buttons(A350MfdWindow window) =>
        window.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().ToList();

    [Fact]
    public void Alt_Shift_F_is_sec_and_alt_F_stays_the_f_pln()
    {
        var rig = Build();
        using var window = rig.Window;
        Assert.True(Press(window, Keys.Alt | Keys.Shift | Keys.F));
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_SEC)" }, rig.Keys());
        Assert.True(Press(window, Keys.Alt | Keys.F));
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_SEC)", "1 (>L:INI_MCDU1_FPLAN)" }, rig.Keys());
        lock (rig.Clicks) Assert.Empty(rig.Clicks);
        Assert.Equal("SEC", A350MfdWindow.ShiftPageKeys[Keys.F]);
        Assert.DoesNotContain("SEC", A350MfdWindow.PageKeys.Values);
    }

    // The cockpit's key for the DIRECT TO page is DIR_TO; the aircraft's DIR variable opens the same page (live 2026-11-27, the first
    // officer's MFD in cruise: both read "ACTIVE/F-PLN/DIRECT TO"), and the window presses the cockpit's.
    [Fact]
    public void Alt_D_presses_the_cockpit_s_dir_to_key()
    {
        var rig = Build();
        using var window = rig.Window;
        Assert.True(Press(window, Keys.Alt | Keys.D));
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_DIR_TO)" }, rig.Keys());
        lock (rig.Clicks) Assert.Empty(rig.Clicks);
    }

    // No key and no button for what the cockpit's KCCU has no key for: the leftover pages (PROG, DATA, MENU), the pages a pilot opens
    // from the menus (FUEL: ACTIVE/FUEL&LOAD, REF: DATA/STATUS), AIRPORT (the F-PLN, which FPLAN opens), and POSITION/REPORT, which
    // no KCCU key opens either.
    [Theory]
    [InlineData(Keys.G, "PROG")]
    [InlineData(Keys.O, "DATA")]
    [InlineData(Keys.U, "MENU")]
    [InlineData(Keys.L, "FUEL")]
    [InlineData(Keys.Y, "REF")]
    [InlineData(Keys.B, "AIRPORT")]
    [InlineData(Keys.P, "POSITION")]
    public void A_key_the_cockpit_does_not_have_is_gone(Keys letter, string page)
    {
        var rig = Build();
        using var window = rig.Window;
        Assert.DoesNotContain(page, A350MfdWindow.PageKeys.Values);
        Assert.DoesNotContain(letter, A350MfdWindow.PageKeys.Keys);
        Assert.False(Press(window, Keys.Alt | letter));
        Assert.Empty(rig.Keys());
        lock (rig.Clicks) Assert.Empty(rig.Clicks);
        Assert.DoesNotContain(Buttons(window), b => b.Text.Replace("&", "").StartsWith(page, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_alt_key_is_a_key_of_the_cockpit_s_kccu()
    {
        var keys = A350MfdWindow.PageKeys.Values.Concat(A350MfdWindow.ShiftPageKeys.Values).Concat(A350MfdWindow.ArrowKeys.Values).ToList();
        Assert.All(keys, k => Assert.Contains(k, A350Kccu.CockpitKeys));
        Assert.All(keys, k => Assert.DoesNotContain(k, A350Kccu.LeftoverKeys));
    }

    [Fact]
    public void The_buttons_are_the_cockpit_s_page_keys()
    {
        var rig = Build();
        using var window = rig.Window;
        Assert.Equal(new[]
        {
            "&INIT", "&F-PLN", "P&ERF", "&RAD NAV", "SEC", "&DIR", "&ATC", "SUR&V", "&CLR", "&MAILBOX", "C/L MENU (&K)", "DES&T",
        }, Buttons(window).Select(b => b.Text));
    }

    // A button is a KCCU key: one press of a key the cockpit has, and never a click on the MFD (no walk through its menus).
    [Fact]
    public void Every_button_presses_one_cockpit_key_and_clicks_nothing()
    {
        var rig = Build();
        using var window = rig.Window;
        var pressed = new List<string>();
        foreach (var button in Buttons(window))
        {
            int before = rig.Keys().Count;
            Click(button);
            var keys = rig.Keys();
            Assert.True(keys.Count == before + 1, button.Text + " pressed " + (keys.Count - before) + " keys");
            pressed.Add(keys[^1]["1 (>L:INI_MCDU1_".Length..^1]);
        }
        Assert.Equal(new[] { "INIT", "FPLAN", "PERF", "RADNAV", "SEC", "DIR_TO", "ATC", "SURV", "CLR", "MAILBOX", "CL_MENU", "DEST" }, pressed);
        Assert.All(pressed, k => Assert.Contains(k, A350Kccu.CockpitKeys));
        lock (rig.Clicks) Assert.Empty(rig.Clicks);
    }

    // SEC has no letter free for an underlined one (S is the scratchpad, E PERF, C CLR), so its button says its key instead.
    [Fact]
    public void The_sec_button_says_its_key_and_presses_sec()
    {
        var rig = Build();
        using var window = rig.Window;
        var sec = Buttons(window).Single(b => b.Text == "SEC");
        Assert.Equal("Alt+Shift+F", sec.AccessibleDescription);
        Assert.True(string.IsNullOrEmpty(sec.AccessibleName));   // a name would shadow the text
        Click(sec);
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_SEC)" }, rig.Keys());
    }

    // A button never drifts from its key: each is pressed through its hotkey's own code, and its underlined letter is that key's.
    [Fact]
    public void Every_button_names_the_hotkey_it_presses()
    {
        Assert.Equal(12, A350MfdWindow.PageButtons.Count);
        foreach (var (text, hotkey, _) in A350MfdWindow.PageButtons)
        {
            Assert.Equal(Keys.Alt, hotkey & Keys.Alt);
            int amp = text.IndexOf('&');
            if (amp < 0)
            {
                Assert.Equal(Keys.Alt | Keys.Shift | Keys.F, hotkey);   // SEC alone
                continue;
            }
            Assert.Equal(Keys.None, hotkey & Keys.Shift);
            Assert.Equal((Keys)char.ToUpperInvariant(text[amp + 1]), hotkey & Keys.KeyCode);
        }
        // Every hotkey a button holds is a KCCU key of the window: a page key, or the shifted SEC. Nothing else has a button.
        Assert.All(A350MfdWindow.PageButtons, b => Assert.True(
            b.Hotkey == (Keys.Alt | Keys.Shift | Keys.F) || A350MfdWindow.PageKeys.ContainsKey(b.Hotkey & Keys.KeyCode), b.Text));
    }
}
