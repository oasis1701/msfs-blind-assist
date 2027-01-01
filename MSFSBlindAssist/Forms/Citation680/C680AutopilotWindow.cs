using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// The GMC 7200 as a grid of buttons (the Ctrl+P panel), under a read-only FMA box that shows the
/// PFD's flight mode annunciator as text. Every button shows its live state from the SimConnect
/// cache, in the words of the variable it reads (the same row the panel shows), and routes its
/// press through the definition's own write router, so the window and the panel can never disagree
/// on a transport. No announcement on press: the screen reader speaks the button, and the label
/// refreshes so the new state reads on focus.
/// </summary>
public class C680AutopilotWindow : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly SkywardC680Definition _def;
    private readonly SimConnectManager _sc;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly IntPtr _previousWindow;
    private readonly List<(Button button, C680ModeButton spec)> _buttons = new();
    private readonly TextBox _fma;
    private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 500 };

    private readonly Action<string, double>? _markUiEcho;
    // Focused presses whose button has not shown its new name yet: the reader has not read them.
    private readonly List<(Button button, C680FocusedPress press)> _unread = new();

    public C680AutopilotWindow(SkywardC680Definition def, SimConnectManager sc, ScreenReaderAnnouncer announcer,
        Action<string, double>? markUiEcho = null)
    {
        _def = def; _sc = sc; _announcer = announcer; _markUiEcho = markUiEcho;
        _previousWindow = GetForegroundWindow();
        Text = "Citation Sovereign+ Autopilot";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = true; KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;

        // Each button: the key a press goes to, whether it toggles that key, the key its state is read from when the
        // press key has none of its own (VNAV, AT), and its Alt letter (C680ModeButtons).
        var rows = C680ModeButtons.AutopilotWindow;
        const int col1 = 15, col2 = 215, w = 190, h = 38, rowH = 48;
        int y = 15, tab = 0;
        // VAT-13: status text is a read-only TextBox, in the tab order, never a Label.
        _fma = new TextBox
        {
            ReadOnly = true, Multiline = true, AccessibleName = "Flight mode annunciator", Location = new Point(col1, y),
            Size = new Size(col2 + w - col1, 3 * h), TabIndex = tab++, Text = FmaText()
        };
        Controls.Add(_fma);
        y += 3 * h + 10;
        for (int i = 0; i < rows.Count; i++)
        {
            var spec = rows[i];
            var b = new Button { Text = spec.Text, AccessibleName = spec.Label, Location = new Point(i % 2 == 0 ? col1 : col2, y), Size = new Size(w, h), TabIndex = tab++ };
            b.Click += (_, _) => Press(b, spec, b.Focused);
            _buttons.Add((b, spec));
            Controls.Add(b);
            if (i % 2 == 1) y += rowH;
        }
        if (rows.Count % 2 == 1) y += rowH;
        string closeText = new C680ModeButton("Close", "", false, null, C680ModeButtons.AutopilotWindowCloseLetter).Text;
        var close = new Button { Text = closeText, AccessibleName = "Close", Location = new Point(col1, y), Size = new Size(col2 + w - col1, h), TabIndex = tab };
        close.Click += (_, _) => Close();
        Controls.Add(close);
        CancelButton = close;
        ClientSize = new Size(col2 + w + 15, y + h + 15);

        _refresh.Tick += (_, _) => RefreshStates();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); } };
        Shown += (_, _) => { RefreshStates(); _buttons[0].button.Focus(); _refresh.Start(); };
        FormClosing += (_, _) =>
        {
            _refresh.Stop(); _refresh.Dispose();
            // Closed before a pressed button showed its new state: nothing read it, so BA confirms it instead.
            if (_unread.Count > 0) _def.ConfirmUnreadPresses(_unread.Select(u => u.press).ToList(), _sc, _announcer);
            _unread.Clear();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    /// <summary>
    /// A press is confirmed once (CORE-7). Pressed with focus on it, the screen reader reads the button's new name
    /// ("AP: Engaged", "HDG: On"), so the row it pressed is marked in MainForm's echo window with the value it should
    /// land on (as the PMDG and MD-11 Ctrl+P windows do) and a mode button tells the FMA, which then leaves out the part
    /// that only repeats that mode. Pressed by its Alt letter from another control, nothing reads it, so the FMA line
    /// (or the row) says it (<see cref="SkywardC680Definition.PressAutopilotButton"/>). Side effects on other rows (YD
    /// with AP) and what the button cannot say ("ROL" when HDG goes off) still speak. A focused press the window
    /// closes on before the button shows its new name is confirmed by BA instead (<see cref="SkywardC680Definition.ConfirmUnreadPresses"/>).
    /// </summary>
    private void Press(Button button, C680ModeButton spec, bool focused)
    {
        if (_def.PressAutopilotButton(spec, focused, _sc, _announcer, _markUiEcho) is { } press)
        {
            _unread.RemoveAll(u => u.button == button);
            _unread.Add((button, press));
        }
        Task.Delay(400).ContinueWith(_ =>
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(RefreshStates); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        });
    }

    /// <summary>One line per FMA slot, as the 757's window lists its FMA columns.</summary>
    private string FmaText() => string.Join(Environment.NewLine, _def.FmaStateRows);

    private void RefreshStates()
    {
        string fma = FmaText();
        if (_fma.Text != fma)
        {
            // Setting Text puts the caret back at the top: keep a reader on the line they were on.
            int line = _fma.Focused ? _fma.GetLineFromCharIndex(_fma.SelectionStart) : 0;
            _fma.Text = fma;
            if (_fma.Focused && _fma.Lines.Length > 0)
            {
                _fma.SelectionStart = _fma.GetFirstCharIndexFromLine(Math.Min(line, _fma.Lines.Length - 1));
                _fma.SelectionLength = 0;
            }
        }
        foreach (var (button, spec) in _buttons)
        {
            // Text keeps the mnemonic ("F&LC: On"); the accessible name is the same words without it.
            string state = _def.AutopilotButtonState(_sc, spec);
            string text = state.Length > 0 ? $"{spec.Text}: {state}" : spec.Text;
            if (button.Text != text)
            {
                button.Text = text; button.AccessibleName = MnemonicLabel.Spoken(text);
                // The focused button's new name is read by the screen reader: its press is confirmed.
                if (button.Focused) _unread.RemoveAll(u => u.button == button);
            }
        }
    }
}
