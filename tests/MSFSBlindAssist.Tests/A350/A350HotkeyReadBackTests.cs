using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The autopilot hotkeys read the button's state back, as the A380 and the FBW A320 do (plan 28, D9).</summary>
public class A350HotkeyReadBackTests
{
    private const string Ap1Row = "A350_FCU_AP_1";

    private readonly SpeechCapture _speech = new();
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly List<int> _waits = new();
    private readonly List<string> _sent = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly IniBuildsA350Definition _def;

    /// <summary>Runs after each wait, with the number of waits so far: a test's way of letting the stream catch up.</summary>
    private Action<int>? _afterWait;

    public A350HotkeyReadBackTests()
    {
        _def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, rpn) => _sent.Add(rpn),
            ReRead = (_, _) => { },
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            Delay = ms =>
            {
                _waits.Add(ms);
                _afterWait?.Invoke(_waits.Count);
                return Task.CompletedTask;
            },
        };
        _def.Attach(_sim);
    }

    /// <summary>The AP 1 light's inputs: its state, its bus powered, the annunciator test off.</summary>
    private void SetAp1(bool on)
    {
        _cache[_def.KeyForInput("INI_ap1_on")] = on ? 1 : 0;
        _cache[A350PanelLamps.DcPowerKey] = 1;
        _cache[A350PanelLamps.AnnLtKey] = 1;
    }

    private void SetAp2(bool on) => _cache[_def.KeyForInput("INI_ap2_on")] = on ? 1 : 0;

    private bool Press(HotkeyAction action) => _def.HandleHotkeyAction(action, _sim, _speech, null!, null!);

    [Fact]
    public void The_ap_hotkey_says_its_new_state_once()
    {
        SetAp1(false);
        Assert.True(_def.TryDescribeControlState(Ap1Row, out var off));
        _afterWait = n => { if (n == 3) SetAp1(true); };   // the stream catches up on the third look
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.True(_def.TryDescribeControlState(Ap1Row, out var on));
        Assert.NotEqual(off, on);
        Assert.Equal(new[] { $"AP 1: {on}" }, _speech.All);
        Assert.Equal(new[] { 300, 150, 150 }, _waits);
    }

    [Fact]
    public void A_state_that_does_not_change_is_said_as_it_stands()
    {
        SetAp1(false);
        Assert.True(_def.TryDescribeControlState(Ap1Row, out var off));
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { $"AP 1: {off}" }, _speech.All);
        Assert.Equal(300 + 150 * 8, _waits.Sum());   // 1500 ms after the press, no longer
    }

    // Review of PR 392: with the lights unread at the press (just loaded, just reconnected) the first reading to arrive, from before
    // the press, differed from nothing and was said as the result ("AP 1: Off" while AP 1 engaged).
    [Fact]
    public void A_state_first_read_after_the_press_is_not_taken_for_its_result()
    {
        _afterWait = n =>
        {
            if (n == 1) SetAp1(false);   // the first reading, from before the press
            if (n == 5) SetAp1(true);    // the press's result
        };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.True(_def.TryDescribeControlState(Ap1Row, out var on));
        Assert.Equal(new[] { $"AP 1: {on}" }, _speech.All);
        Assert.Equal(300 + 150 * 8, _waits.Sum());
    }

    [Fact]
    public void An_unread_state_says_pressed()
    {
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { "AP 1 pressed" }, _speech.All);
        Assert.Equal(300 + 150 * 8, _waits.Sum());
    }

    [Fact]
    public void A_refused_press_says_no_read_back()
    {
        SetAp1(false);
        var refusing = new IniBuildsA350Definition
        {
            CanLand = _ => false,   // the write path says why: unavailable
            Send = (_, rpn) => _sent.Add(rpn),
            ReRead = (_, _) => { },
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            Delay = ms => { _waits.Add(ms); return Task.CompletedTask; },
        };
        refusing.Attach(_sim);
        Assert.True(refusing.HandleHotkeyAction(HotkeyAction.ToggleAutopilot1, _sim, _speech, null!, null!));
        Assert.Empty(_waits);
        Assert.Empty(_sent);
        Assert.Equal(new[] { "AP 1 unavailable" }, _speech.All);   // the write path's own word, and no read-back after it
    }

    [Fact]
    public void A_window_press_says_no_read_back()
    {
        SetAp1(false);
        Assert.True(_def.PressRow(Ap1Row, _sim, _speech));   // a window's origin
        Assert.Empty(_waits);
        Assert.DoesNotContain(_speech.All, s => s.StartsWith("AP 1:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HotkeyAction.FCUSpeedPush)]
    [InlineData(HotkeyAction.FCUSpeedPull)]
    [InlineData(HotkeyAction.FCUHeadingPush)]
    [InlineData(HotkeyAction.FCUAltitudePull)]
    [InlineData(HotkeyAction.FCUVSPush)]
    public void A_knob_hotkey_says_no_read_back(HotkeyAction action)
    {
        Assert.DoesNotContain(action, A350Hotkeys.ReadBackActions);
        Assert.True(Press(action));
        Assert.Empty(_waits);   // Task 13's mode call-out is its word
    }

    [Fact]
    public void The_read_back_actions_are_the_five_buttons()
    {
        Assert.Equal(
            new[] { HotkeyAction.ToggleApproachMode, HotkeyAction.ToggleAutopilot1, HotkeyAction.ToggleAutopilot2, HotkeyAction.ToggleAutothrust, HotkeyAction.ToggleLocalizer }
                .OrderBy(a => a),
            A350Hotkeys.ReadBackActions.OrderBy(a => a));
        Assert.All(A350Hotkeys.ReadBackActions, a => Assert.True(A350Hotkeys.PressRows.ContainsKey(a)));
    }

    [Fact]
    public void A_newer_press_takes_over_and_says_the_state_as_it_finally_stands()
    {
        SetAp1(false);
        _afterWait = n =>
        {
            if (n != 1) return;
            // The pilot presses again while the first read-back waits, before the stream has caught up: the second press
            // sees the stale "Off" as its state before. The stream shows the first press's result (On), then the second's (Off).
            _afterWait = m =>
            {
                if (m == 5) SetAp1(true);
                if (m == 8) SetAp1(false);
            };
            Press(HotkeyAction.ToggleAutopilot1);
        };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { "AP 1: Off" }, _speech.All);
        Assert.Equal(300 + 300 + 150 * 8, _waits.Sum());   // the second waits the whole window
    }

    [Fact]
    public void A_press_of_another_button_leaves_the_first_read_back_alone()
    {
        SetAp1(false);
        SetAp2(false);
        _afterWait = n =>
        {
            if (n != 1) return;
            _afterWait = m => { if (m == 2) { SetAp1(true); SetAp2(true); } };   // the stream catches up
            Press(HotkeyAction.ToggleAutopilot2);   // AP 2 within AP 1's window
        };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { "AP 2: On", "AP 1: On" }, _speech.All);
    }

    [Fact]
    public void The_words_are_the_panel_labels_on_and_off()
    {
        SetAp1(false);
        _afterWait = n => { if (n == 2) SetAp1(true); };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { "AP 1: On" }, _speech.All);
        _speech.All.Clear();
        int mark = _waits.Count;
        _afterWait = n => { if (n == mark + 2) SetAp1(false); };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Equal(new[] { "AP 1: Off" }, _speech.All);
    }

    [Fact]
    public void A_disposed_aircraft_says_nothing()
    {
        SetAp1(false);
        _afterWait = n => { if (n == 1) _def.Dispose(); };
        Assert.True(Press(HotkeyAction.ToggleAutopilot1));
        Assert.Empty(_speech.All);
    }

    // ---- Shift+5 ----

    // A read-out, not a press: it says its words at once, interrupting (2.0.0: the alpha speeds come from the PFD's speed scale, plan
    // v2-06 Task 5, and with no display running they are not available).
    [Fact]
    public void An_unread_alpha_speed_is_not_available()
    {
        Assert.True(Press(HotkeyAction.ReadSpeedVS));
        Assert.Equal("Alpha protection not available", Assert.Single(_speech.Interrupts));
    }
}
