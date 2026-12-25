using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The printer's paper, in a text box to read line by line (<see cref="A350Printout"/>). While the window is open the paper is read
/// every few seconds, so a new printout shows at once; the background says it (<see cref="A350PrinterWatch"/>). F5 reads it now, Escape
/// closes.
/// </summary>
public sealed class A350PrinterWindow : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const int ReadEveryMs = 3000;

    private readonly Func<Task<string?>> _read;
    private readonly TextBox _paper;
    private readonly System.Windows.Forms.Timer _timer;
    private IntPtr _previousWindow;
    private string? _shown;
    private bool _reading, _asked;

    /// <summary>What the box holds while no paper was read yet, and what F5 says when the printer does not answer.</summary>
    internal const string Unreadable = "The printer cannot be read at the moment";

    private readonly ScreenReaderAnnouncer _announcer;

    public A350PrinterWindow(Func<Task<string?>> read, ScreenReaderAnnouncer announcer)
    {
        _read = read;
        _announcer = announcer;

        Text = "A350 printer";
        Size = new Size(760, 560);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _paper = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            TabStop = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill,
            AccessibleName = "Printout",
            Font = new Font(FontFamily.GenericMonospace, 10),
        };
        Controls.Add(_paper);
        ActiveControl = _paper;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5)
            {
                e.Handled = e.SuppressKeyPress = true;
                _ = RefreshAsync(asked: true);
            }
        };

        _timer = new System.Windows.Forms.Timer { Interval = ReadEveryMs };
        _timer.Tick += (_, _) => _ = RefreshAsync(asked: false);
        Shown += (_, _) => { _ = RefreshAsync(asked: false); _timer.Start(); };
        FormClosed += (_, _) => _timer.Stop();
    }

    /// <summary>Shows the window with focus on the paper; on an open one, brings it forward.</summary>
    public void ShowForm()
    {
        if (!Visible) _previousWindow = GetForegroundWindow();
        Show();
        BringToFront();
        Activate();
        _paper.Focus();
    }

    /// <summary>Reads the paper into the box. A printer that does not answer is said in the box while nothing was read yet, a printout
    /// already shown stays; and F5 (<paramref name="asked"/>) says it, as an empty box and no answer sound like no paper.</summary>
    private async Task RefreshAsync(bool asked)
    {
        _asked |= asked;   // F5 during a read of the timer's is answered by that read
        if (_reading) return;
        _reading = true;
        try
        {
            string? raw = await _read();
            if (IsDisposed) return;
            if (raw == null)
            {
                if (_shown == null && _paper.Text != Unreadable)
                    _paper.Text = Unreadable;
                if (_asked)
                    _announcer.AnnounceImmediate(Unreadable);
                return;
            }
            string text = A350Printout.Text(raw);
            if (text == _shown) return;
            _shown = text;
            _paper.Text = text;
            _paper.SelectionStart = 0;
            _paper.SelectionLength = 0;
        }
        catch (Exception ex)
        {
            Log.Debug("A350", $"Printer window: {ex.Message}");
        }
        finally { _reading = _asked = false; }
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    /// <summary>The foreground goes back to the window that had it as this one opened, whatever closed it (a cancelled close keeps it).</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && _previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
