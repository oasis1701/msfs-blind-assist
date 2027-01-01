using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MSFSBlindAssist.Forms.DA40;

/// <summary>
/// Output Alt+E, the E/WD key: the CAS messages, a blank line, then the engine gauges with their arcs, on the model
/// of the C680's Alt+E window. A live list, not one long sentence: a pilot cannot hear a part of fourteen readings
/// again.
///
/// It is read again once a second through <see cref="DisplayList.UpdateInPlace"/> and never speaks: a new CAS
/// message is said by the watcher, whether or not this window is open. The pilot's line stays theirs when a message
/// above it comes or goes (<see cref="PlaceAfter"/>).
///
/// The rows come from the definition's own display overrides, so a value can never disagree with the panel showing
/// it; the arc is part of the reading ("85 degrees celsius, green").
///
/// It opens and closes like the FBW E/WD window (<see cref="FbwEwdWindow"/>): unowned and centred on the screen,
/// brought to the front over the sim, and focus goes back to the window the pilot pressed the key in when it closes.
/// Owned by BA's main window it came up over BA instead (user report 2026-10-28).
/// </summary>
public sealed class CowsDA40CasForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly DisplayListBox _list;
    private readonly System.Windows.Forms.Timer _tick;
    private readonly Func<IReadOnlyList<string>> _readCas, _readEngine;
    private IntPtr _previousWindow;
    private int _casCount;

    private readonly Button? _acknowledge;
    private readonly Func<string>? _unacknowledged;

    internal DisplayListBox List => _list;
    internal Button? AcknowledgeButton => _acknowledge;

    /// <param name="unacknowledged">What waits to be acknowledged, "Warning" or "Caution", "" for nothing.</param>
    /// <param name="acknowledge">The acknowledge button's press, which speaks its own answer.</param>
    public CowsDA40CasForm(Func<IReadOnlyList<string>> readCas, Func<IReadOnlyList<string>> readEngine,
        Func<string>? unacknowledged = null, Action? acknowledge = null)
    {
        (_readCas, _readEngine) = (readCas, readEngine);
        _unacknowledged = unacknowledged;

        Text = "CAS and Engine";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(460, 400);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _list = new DisplayListBox { Dock = DockStyle.Fill, AccessibleName = "CAS messages and engine", SelectFirstOnPopulate = true, TabIndex = 0 };
        Controls.Add(_list);
        if (unacknowledged != null && acknowledge != null)
        {
            // As on the C680's window: docked after the list, so it sits above it, while the list keeps the first tab
            // stop, and the focus after a press.
            _acknowledge = new Button { Dock = DockStyle.Top, AutoSize = true, TabIndex = 1, Text = AcknowledgeText("") };
            _acknowledge.Click += (_, _) => { acknowledge(); _list.Focus(); };
            Controls.Add(_acknowledge);
        }

        // Same cadence as the panel status displays. A blind pilot reading a row must not
        // have it rewritten under them faster than they can hear it.
        _tick = new System.Windows.Forms.Timer { Interval = 1000 };
        _tick.Tick += (_, _) => RefreshRows();

        FormClosed += (_, _) =>
        {
            _tick.Stop();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    /// <summary>
    /// Opens the window, or brings it back to the front when it is already open, the same
    /// steps as the MCDU windows' ShowForm.
    /// </summary>
    public void ShowForm()
    {
        IntPtr foreground = GetForegroundWindow();
        if (!IsHandleCreated || foreground != Handle) _previousWindow = foreground;
        RefreshRows();   // before it shows, so the first line is there when the focus lands on it
        Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        ActiveControl = _list;
        _list.Focus();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _tick.Start();
    }

    /// <summary>Escape closes; F5 refreshes now, the same two keys every display here uses.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == Keys.F5) { RefreshRows(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal void RefreshRows()
    {
        if (IsDisposed) return;
        IReadOnlyList<string> cas, engine;
        try { (cas, engine) = (_readCas(), _readEngine()); }
        catch { return; }   // a read that throws must not kill the window

        int selected = _list.SelectedIndex;
        string line = _list.SelectedItem as string ?? "";
        _list.SetLines(LinesOf(cas, engine));

        int place = Math.Min(PlaceAfter(selected, line, _casCount, cas), _list.Items.Count - 1);
        if (place >= 0 && place != _list.SelectedIndex) _list.SelectedIndex = place;
        _casCount = cas.Count;

        if (_acknowledge != null && AcknowledgeText(_unacknowledged!()) is var text && text != _acknowledge.Text)
            _acknowledge.Text = text;
    }

    /// <summary>The button with what it would acknowledge, "Acknowledge warning", so it says whether anything waits.</summary>
    internal static string AcknowledgeText(string unacknowledged)
        => unacknowledged.Length == 0 ? "&Acknowledge, nothing new" : $"&Acknowledge {unacknowledged.ToLowerInvariant()}";

    internal static List<string> LinesOf(IReadOnlyList<string> cas, IReadOnlyList<string> engine)
    {
        var lines = new List<string>(cas) { "" };
        if (engine.Count == 0) lines.Add("Engine readings not available yet");
        else lines.AddRange(engine);
        return lines;
    }

    /// <summary>
    /// The pilot's row once the messages have changed, -1 for none. ⚠️ The list's own reconcile follows a row by its
    /// text, which is not enough here: a gauge below the messages changes its value in the very tick a caution pushes
    /// it down, and the pilot would be left on another gauge. A message that has gone leaves them on the messages.
    /// </summary>
    internal static int PlaceAfter(int selected, string line, int casBefore, IReadOnlyList<string> cas)
    {
        if (selected < 0) return -1;
        if (selected >= casBefore) return selected - casBefore + cas.Count;
        int at = cas.ToList().IndexOf(line);
        return at >= 0 ? at : Math.Min(selected, cas.Count - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _tick.Stop(); _tick.Dispose(); }
        base.Dispose(disposing);
    }
}
