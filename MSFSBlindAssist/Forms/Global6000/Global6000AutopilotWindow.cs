using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// The Global 6000's autopilot window (Ctrl+P): the engaged modes, the four targets with their Set
/// buttons, then one button per Flight Control Panel and thrust-lever control in the manual's
/// left-to-right order (<see cref="IniBuildsGlobal6000Definition.FcpOrder"/>). A button whose control
/// has a readable state shows it ("Heading: On"); its caption is refreshed from the variable cache on
/// a UI timer, so nothing is pushed here from another thread. A press marks the state variable in
/// MainForm's echo window first, so the background announcement does not repeat what the caption
/// says; a control with no readable state says "<name> pressed" (CORE-7).
/// </summary>
public sealed class Global6000AutopilotWindow : Form
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly IniBuildsGlobal6000Definition _def;
    private readonly SimConnectManager _sim;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Action<string, double>? _markEcho;
    private IntPtr _previousWindow;

    private TextBox _lateral = null!;
    private TextBox _vertical = null!;
    private TextBox _autothrottle = null!;
    private readonly List<(TextBox Box, string Key, string Unit)> _targets = new();
    private readonly List<(Button Button, FcpControl Control)> _buttons = new();
    private System.Windows.Forms.Timer _refresh = null!;

    public Global6000AutopilotWindow(IniBuildsGlobal6000Definition def, SimConnectManager sim,
        ScreenReaderAnnouncer announcer, Action<string, double>? markEcho)
    {
        _def = def;
        _sim = sim;
        _announcer = announcer;
        _markEcho = markEcho;
        BuildForm();
    }

    private void BuildForm()
    {
        SuspendLayout();
        Text = "Global 6000 Autopilot";
        AccessibleName = "Global 6000 Autopilot";
        AccessibleDescription = "Engaged modes, targets, and the flight control panel buttons.";
        ClientSize = new Size(560, 700);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Escape) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            Close();
        };

        int y = 10;
        // Read-only text boxes, never labels, so the reader reaches them in the tab order (VAT-13).
        _lateral = AddReadOnly("Lateral modes", ref y);
        _vertical = AddReadOnly("Vertical modes", ref y);
        _autothrottle = AddReadOnly("Autothrottle", ref y);

        y = AddTarget("Heading target", "AP_HDG_TARGET", "degrees", HotkeyAction.FCUSetHeading, y);
        y = AddTarget("Speed target", "AP_SPD_TARGET", "knots", HotkeyAction.FCUSetSpeed, y);
        y = AddTarget("Altitude target", "AP_ALT_TARGET", "feet", HotkeyAction.FCUSetAltitude, y);
        y = AddTarget("Vertical speed target", "AP_VS_TARGET", "feet per minute", HotkeyAction.FCUSetVS, y);
        y += 6;

        // One button per FCP control, three to a row, in FcpOrder: the tab order is the panel's.
        int col = 0;
        foreach (var control in IniBuildsGlobal6000Definition.FcpOrder)
        {
            var b = new Button
            {
                Text = control.Name,
                AccessibleName = control.Name,
                Location = new Point(10 + col * 182, y),
                Size = new Size(176, 30),
            };
            var captured = control;
            b.Click += (s, e) => Press(captured);
            _buttons.Add((b, control));
            Controls.Add(b);
            if (++col == 3) { col = 0; y += 34; }
        }
        if (col != 0) y += 34;

        var close = new Button { Text = "&Close", Location = new Point(10, y + 6), Size = new Size(100, 30) };
        close.Click += (s, e) => Close();
        Controls.Add(close);

        // Hide on close, as the other autopilot windows: a real shutdown still goes through.
        MonitorManagerShared.HideOnClose(this, () =>
        {
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        });

        _refresh = new System.Windows.Forms.Timer { Interval = 500 };
        _refresh.Tick += (s, e) => RefreshStates();
        ResumeLayout(false);
    }

    private TextBox AddReadOnly(string name, ref int y)
    {
        Controls.Add(new Label { Text = name, Location = new Point(10, y + 4), Size = new Size(160, 20) });
        var box = new TextBox
        {
            ReadOnly = true,
            TabStop = true,
            Location = new Point(170, y),
            Size = new Size(380, 24),
            AccessibleName = name,
        };
        Controls.Add(box);
        y += 30;
        return box;
    }

    private int AddTarget(string name, string key, string unit, HotkeyAction dialog, int y)
    {
        var box = AddReadOnly(name, ref y);
        box.Size = new Size(270, 24);
        var set = new Button
        {
            Text = "Set...",
            AccessibleName = $"Set {name.ToLowerInvariant()}",
            Location = new Point(450, y - 30),
            Size = new Size(100, 26),
        };
        set.Click += (s, e) => _def.OpenTargetDialog(dialog, _sim, _announcer, this);
        Controls.Add(set);
        _targets.Add((box, key, unit));
        return y;
    }

    private void Press(FcpControl control)
    {
        if (control.StateVar != null) _markEcho?.Invoke(control.StateVar, 0);
        _def.PressFcp(control, _sim, _announcer);
    }

    private void RefreshStates()
    {
        SetText(_lateral, IniBuildsGlobal6000Definition.ActiveModes(
            IniBuildsGlobal6000Definition.LateralModes.Select(m => (m.Name, Val(m.Key)))));
        SetText(_vertical, IniBuildsGlobal6000Definition.ActiveModes(
            IniBuildsGlobal6000Definition.VerticalModes.Select(m => (m.Name, Val(m.Key)))));
        // The aircraft shows the autothrottle in no sim variable (measured 2026-12-11).
        SetText(_autothrottle, "Not available: the aircraft does not publish it");
        foreach (var (box, key, unit) in _targets)
            SetText(box, IniBuildsGlobal6000Definition.TargetText(Val(key), unit));

        var vars = _def.GetVariables();
        foreach (var (button, control) in _buttons)
        {
            if (control.StateVar == null || !vars.TryGetValue(control.StateVar, out var def)) continue;
            string state = Val(control.StateVar) is double v
                ? (def.ValueDescriptions.TryGetValue(v, out var d) ? d : "unknown")
                : "not available";
            string text = $"{control.Name}: {state}";
            if (button.Text == text) continue;   // only a change is assigned, so a stable caption is never re-read
            button.Text = text;
            button.AccessibleName = text;
        }
    }

    private static void SetText(TextBox box, string text)
    {
        if (box.Text != text) box.Text = text;
    }

    private double? Val(string key) => _sim.GetCachedVariableValue(key);

    public void ShowForm()
    {
        _previousWindow = GetForegroundWindow();
        RefreshStates();
        _refresh.Start();
        Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        ActiveControl = _lateral;
        _lateral.Focus();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) _refresh?.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        // Close() is cancelled by the hide-on-close guard, so the timer is torn down here.
        if (disposing)
        {
            _refresh?.Stop();
            _refresh?.Dispose();
        }
        base.Dispose(disposing);
    }
}
