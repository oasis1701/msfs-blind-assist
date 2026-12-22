using System.Runtime.InteropServices;
using MSFSBlindAssist.Aircraft.Citation680;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// The Alt+E window: the live CAS list (warnings first) then a blank line and the MFD's engine
/// strip, refreshed in place once a second so the caret stays put. F5 re-reads, Escape closes.
/// </summary>
public sealed class C680CasForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly C680CasMonitor _monitor;
    private readonly Func<Task<List<string>>> _engineStrip;
    private readonly DisplayListBox _box;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly IntPtr _previousWindow;
    private List<string> _eis = new() { "Engine strip: reading…" };
    private bool _refreshing;

    /// <summary>
    /// The buttons above the list, each a label (with its access key) and the cockpit control it presses: the
    /// glareshield's MASTER CAUTION and MASTER WARNING acknowledge buttons. <paramref name="press"/> is the
    /// definition's own panel press, so the write and its feedback are the glareshield button's ([C680-1]).
    /// </summary>
    public C680CasForm(C680CasMonitor monitor, Func<Task<List<string>>> engineStrip,
        IReadOnlyList<(string label, string controlKey)>? buttons = null, Action<string>? press = null)
    {
        _monitor = monitor; _engineStrip = engineStrip;
        _previousWindow = GetForegroundWindow();
        Text = "Citation Sovereign+ CAS and Engines";
        Size = new Size(560, 480);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        MinimizeBox = true; ShowInTaskbar = true; KeyPreview = true;

        _box = new DisplayListBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 10f), AccessibleName = "CAS and engine indications", TabIndex = 0 };
        Controls.Add(_box);
        if (buttons is { Count: > 0 } && press != null)
        {
            // Docked after the list, so it sits above it; the list keeps the first tab stop and the focus.
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, TabIndex = 1 };
            int tab = 0;
            foreach (var (label, key) in buttons)
            {
                var b = new Button { Text = label, AutoSize = true, TabIndex = tab++, UseMnemonic = true };
                // The press goes out and the focus returns to the list, where ", new" leaves the line (CORE-7: nothing said here).
                b.Click += (_, _) => { press(key); _box.Focus(); };
                bar.Controls.Add(b);
            }
            Controls.Add(bar);
        }

        _timer.Tick += async (_, _) => await RefreshAsync();
        _monitor.Changed += Render;
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.F5) { e.Handled = true; await RefreshAsync(); }
        };
        Shown += async (_, _) => { _box.Focus(); await RefreshAsync(); _timer.Start(); };
        FormClosing += (_, _) =>
        {
            _timer.Stop(); _timer.Dispose();
            _monitor.Changed -= Render;
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    private async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var rows = await _engineStrip();
            if (rows.Count > 0) _eis = rows;
            else if (_eis.Count == 1 && _eis[0].StartsWith("Engine strip", StringComparison.Ordinal)) _eis = new List<string> { "Engine strip: the MFD is not answering (dark, or another window holds it)" };
        }
        catch { }
        finally { _refreshing = false; }
        Render();
    }

    private void Render()
    {
        if (IsDisposed) return;
        var lines = new List<string>(_monitor.Lines()) { "" };
        lines.AddRange(_eis);
        _box.SetLines(lines);
        if (_box.SelectedIndex < 0 && _box.Items.Count > 0) _box.SelectedIndex = 0;
    }
}
