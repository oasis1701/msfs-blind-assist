using System.Windows.Forms;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 28 task 2: the FCU value dialogs hold the value field and the knob only, as the A380's; the window's line
/// is read by Shift+S, H, A and V, not by a read-only box between the field and the buttons.</summary>
public class A350FcuDialogTests
{
    public static IEnumerable<object[]> Actions() => new[]
    {
        new object[] { HotkeyAction.FCUSetSpeed }, new object[] { HotkeyAction.FCUSetHeading },
        new object[] { HotkeyAction.FCUSetAltitude }, new object[] { HotkeyAction.FCUSetVS },
    };

    // Live 2026-12-24: the altitude window's Close lay over half of "ALT (level off)".
    [Theory]
    [InlineData(HotkeyAction.FCUSetSpeed), InlineData(HotkeyAction.FCUSetHeading), InlineData(HotkeyAction.FCUSetAltitude), InlineData(HotkeyAction.FCUSetVS)]
    public void No_control_lies_over_another(HotkeyAction action)
    {
        using var window = Build(action);
        var controls = window.Controls.Cast<System.Windows.Forms.Control>().ToList();
        foreach (var a in controls)
        {
            Assert.True(window.ClientRectangle.Contains(a.Bounds), $"{a.Text} is cut off");
            Assert.All(controls.Where(b => b != a), b => Assert.False(a.Bounds.IntersectsWith(b.Bounds), $"{a.Text} over {b.Text}"));
        }
    }

    private static A350FcuValueWindow Build(HotkeyAction action) =>
        new(new MSFSBlindAssist.Aircraft.IniBuildsA350Definition(), A350FcuValueWindow.For(action),
            new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero), new SpeechCapture());

    // Flown 2026-12-24: with the altitude dialog left open the heading key brought THAT forward, and the heading typed (175) became an
    // altitude of 200 ft. Each value has its own dialog, and asking for one again brings the same one back.
    [Fact]
    public void An_open_altitude_dialog_never_answers_the_heading_key()
    {
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition();
        var open = typeof(MSFSBlindAssist.Aircraft.BaseAircraftDefinition)
            .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Single(m => m.Name == "ShowTrackedWindow" && m.GetParameters().Length == 3)
            .MakeGenericMethod(typeof(A350FcuValueWindow));
        var shown = new List<string>();
        void Press(HotkeyAction action) => open.Invoke(def, new object?[]
            { A350FcuValueWindow.For(action).Title, (Func<A350FcuValueWindow>)(() => Build(action)), (Action<A350FcuValueWindow>)(w => shown.Add(w.Text)) });
        try
        {
            Press(HotkeyAction.FCUSetAltitude);
            Press(HotkeyAction.FCUSetHeading);
            Press(HotkeyAction.FCUSetAltitude);
            Assert.Equal(new[] { "Set FCU Altitude", "Set FCU Heading", "Set FCU Altitude" }, shown);
        }
        finally { def.DisposeTrackedWindows(); }
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void A_value_dialog_holds_one_text_box(HotkeyAction action)
    {
        using var window = Build(action);
        var box = Assert.Single(window.Controls.OfType<TextBox>());
        Assert.False(box.ReadOnly);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void Its_tab_order_is_value_push_pull_extras_close(HotkeyAction action)
    {
        var spec = A350FcuValueWindow.For(action);
        using var window = Build(action);
        var ordered = window.Controls.OfType<Control>().Where(c => c is TextBox or Button).OrderBy(c => c.TabIndex).ToList();
        Assert.Equal(Enumerable.Range(0, ordered.Count), ordered.Select(c => c.TabIndex));
        Assert.IsType<TextBox>(ordered[0]);
        Assert.Equal(spec.ValueLabel + " push", ordered[1].AccessibleName);
        Assert.Equal(spec.ValueLabel + " pull", ordered[2].AccessibleName);
        Assert.Equal(3 + spec.Extras.Count + 1, ordered.Count);
        Assert.Equal("Close", ordered[^1].AccessibleName);
    }

    // The owner, 2026-11-25: "Altitude knob push" is "Altitude push" in the Fenix, and "Altitude knob push: selected" suggests the
    // push selects. The knob's buttons read "Altitude push" and "Altitude pull" and never carry a state, before or after a press.
    [Theory]
    [InlineData(HotkeyAction.FCUSetSpeed, "Speed push", "Speed pull")]
    [InlineData(HotkeyAction.FCUSetHeading, "Heading push", "Heading pull")]
    [InlineData(HotkeyAction.FCUSetAltitude, "Altitude push", "Altitude pull")]
    [InlineData(HotkeyAction.FCUSetVS, "V/S or FPA push", "V/S or FPA pull")]
    public void The_knob_buttons_read_short_and_carry_no_mode(HotkeyAction action, string push, string pull)
    {
        var cache = new Dictionary<string, double>();
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition
        {
            Cached = (_, key) => cache.TryGetValue(key, out var v) ? v : null,
            Send = (_, _) => { }, ReRead = (_, _) => { }, CanLand = _ => true, Delay = _ => new TaskCompletionSource().Task,
        };
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        foreach (var var in new[] { "INI_MANAGED_SPEED", "INI_ROLL_MODE", "INI_FCU_HDG_DOT", "INI_FCU_ALT_DOT", "INI_PITCH_MODE" })
            cache[def.KeyForInput(var)] = 1;
        using var window = new A350FcuValueWindow(def, A350FcuValueWindow.For(action), sim, new SpeechCapture());
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var refresh = typeof(A350FcuWindowBase).GetMethod("RefreshStates", Hidden)!;
        refresh.Invoke(window, null);   // the labels as the window first paints them
        var buttons = window.Controls.OfType<Button>().OrderBy(b => b.TabIndex).Take(2).ToList();
        Assert.Equal(new[] { push, pull }, buttons.Select(b => b.Text));
        foreach (var b in buttons)
            typeof(Control).GetMethod("OnClick", Hidden)!.Invoke(b, new object[] { EventArgs.Empty });   // a press repaints the labels
        refresh.Invoke(window, null);
        Assert.Equal(new[] { push, pull }, buttons.Select(b => b.Text));
        Assert.Equal(new[] { push, pull }, buttons.Select(b => b.AccessibleName));
    }

    [Fact]
    public void A_value_that_is_no_number_says_the_fleets_words()
    {
        var said = new List<string>();
        Assert.False(A350BaroWindow.SubmitQnh("abc", _ => { }, said.Add));
        Assert.Equal(new[] { "Invalid number format" }, said);
        Assert.Equal("Invalid number format", A350FcuWindowBase.InvalidNumber);
    }

    // Deferred 2: the FCU value field's own path, with Enter on the field.
    [Theory]
    [MemberData(nameof(Actions))]
    public void Enter_on_a_value_that_is_no_number_says_so_and_presses_nothing(HotkeyAction action)
    {
        var speech = new SpeechCapture();
        var sent = new List<string>();
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition { Send = (_, rpn) => sent.Add(rpn) };
        using var window = new A350FcuValueWindow(def, A350FcuValueWindow.For(action), new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero), speech);
        var box = window.Controls.OfType<TextBox>().Single();
        box.Text = "12x";
        var enter = new KeyEventArgs(Keys.Enter);
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(box, new object[] { enter });
        Assert.True(enter.SuppressKeyPress);
        Assert.Equal(new[] { "Invalid number format" }, speech.Interrupts);
        Assert.Empty(sent);
    }
}
