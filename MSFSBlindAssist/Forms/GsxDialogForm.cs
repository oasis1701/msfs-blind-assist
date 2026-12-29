// GsxDialogForm — the accessible stand-in for a dialog GSX shows inside the simulator.
//
// An airport or aircraft profile can make GSX ask a question (messageBox, inputBox, choiceBox)
// or show a progress bar. GSX draws those in an in-sim panel no screen reader sees, and a
// question holds GSX's script until it is answered: the pilot hears nothing and the requested
// service never starts. This window shows the same dialog with standard controls and sends the
// pilot's answer back.
//
// One instance, owned by MainForm, rebuilt for each dialog and HIDDEN, never closed, between
// them. MainForm decides when it shows (GsxDialogWatcher's events); this file decides how it
// looks, what gets focus, what is spoken and what a key does.
//
// Keys (GDLG-5, the owner's decision of 2026-12-08, "No, buttons only"): the window takes the
// keyboard as it appears, so a key already on its way to the simulator lands in it, and a
// profile may store an answer for good. Therefore NO AcceptButton, NO CancelButton, no Alt
// mnemonics, and the first focus is never on a button. The pilot answers by tabbing to a
// button and pressing it. Do not add a shortcut that answers.
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Services.Gsx.Dialogs;
using MSFSBlindAssist.Utils;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms;

public sealed class GsxDialogForm : Form
{
    /// <summary>How long after showing the window it is checked for really being in front.</summary>
    public const int ForegroundCheckMs = 300;

    // After the stronger try, Windows needs a moment before the foreground window reads true.
    private const int ForceSettleMs = 200;

    private const int MaxVisibleChoices = 8;

    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<GsxDialog, string, int?, IReadOnlyList<string>, Task<GsxDialogAnswerResult>> _answer;

    private readonly TableLayoutPanel _layout;
    private readonly List<TextBox> _inputBoxes = new();
    private TextBox? _messageBox;
    private ListBox? _choiceList;
    private TextBox? _progressBox;

    // The window that had the keyboard before this one took it; it gets it back.
    private IntPtr _previousForeground;

    // Bumped whenever the window is shown, hidden or rebuilt: a pending foreground check that
    // finds another number belongs to a showing that has moved on.
    private int _sequence;

    // Which press is taken and what becomes of an answer's result. It follows the DIALOG the
    // window holds, not the window being on screen: bringing the window back mid-answer must
    // not unlock the buttons, and putting it away must not swallow a failure.
    private readonly GsxDialogAnswerLock _answerLock = new();

    /// <param name="answer">Sends (dialog, button answer name, GSX's index of the chosen row or null, the text fields' values) to GSX.</param>
    public GsxDialogForm(
        ScreenReaderAnnouncer announcer,
        Func<GsxDialog, string, int?, IReadOnlyList<string>, Task<GsxDialogAnswerResult>> answer)
    {
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        _answer = answer ?? throw new ArgumentNullException(nameof(answer));

        Text = GsxDialog.DefaultCaption;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(640, 480);
        MinimumSize = new Size(420, 300);
        ShowInTaskbar = true;
        KeyPreview = true;
        // GDLG-5: deliberately no AcceptButton and no CancelButton.

        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(8),
        };
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Controls.Add(_layout);
    }

    /// <summary>The dialog this window is built for, showing or hidden; null when there is none.</summary>
    public GsxDialog? ShownDialog { get; private set; }

    /// <summary>
    /// Builds the window for <paramref name="dialog"/>, brings it to the front and speaks what
    /// the screen reader will not say by itself. When Windows refuses to bring it to the front,
    /// the whole dialog is spoken instead and the window waits behind the simulator.
    /// </summary>
    public void ShowFor(GsxDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        IntPtr foreground = WindowForeground.Current();
        if (foreground != Handle) _previousForeground = foreground;

        int sequence = ++_sequence;
        if (ShownDialog is { } shown && IsSameDialog(shown, dialog))
        {
            // Brought back (Access GSX) with the dialog it already holds: what the pilot typed
            // and selected stays, and so does an answer that is on its way; a progress bar
            // gets its newest message and percent.
            UpdateProgress(dialog);
        }
        else
        {
            _answerLock.DialogChanged();
            Rebuild(dialog);
        }
        ShownDialog = dialog;

        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        // The app's way of coming to the front (ShowAccessGSXForm does the same).
        TopMost = true;
        TopMost = false;
        BringToFront();
        Activate();
        FocusFirstControl();

        _ = SpeakOnceInFrontAsync(dialog, sequence);
    }

    // The tracker's own idea of "still the same dialog": a question by its number and message,
    // a progress bar by its number alone (its message changes while it runs).
    private static bool IsSameDialog(GsxDialog a, GsxDialog b) =>
        a.Number == b.Number && a.Kind == b.Kind
        && (a.Kind == GsxDialogKind.Progress || string.Equals(a.Text, b.Text, StringComparison.Ordinal));

    /// <summary>A progress bar's message and percent, in place: no focus change, no speech.</summary>
    public void UpdateProgress(GsxDialog dialog)
    {
        if (dialog is null || ShownDialog is not { Kind: GsxDialogKind.Progress } shown) return;
        if (dialog.Kind != GsxDialogKind.Progress || dialog.Number != shown.Number) return;

        ShownDialog = dialog;
        SetTextIfChanged(_messageBox, WindowsLines(dialog.Text));
        if (dialog.ProgressPercent is int percent) SetTextIfChanged(_progressBox, GsxDialogSpeech.PercentText(percent));
    }

    /// <summary>GSX no longer shows the dialog: hide, forget it, and give the keyboard back.</summary>
    public void CloseDialog()
    {
        _sequence++;
        _answerLock.DialogChanged();
        ShownDialog = null;
        HideAndGiveKeyboardBack();
    }

    // ── Keys ─────────────────────────────────────────────────────────────────────────────

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            // Esc never answers (GDLG-5). A progress bar holds nothing up, so there Esc puts
            // the window away; a question stays until a button is pressed or Alt+F4 hides it.
            if (ShownDialog is { Kind: GsxDialogKind.Progress }) HideWithoutAnswering();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 or the close box: hide without answering. GSX keeps waiting, and opening
        // Access GSX brings the window back (MainForm.ShowAccessGSXForm).
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideWithoutAnswering();
            return;
        }
        base.OnFormClosing(e);
    }

    private void HideWithoutAnswering()
    {
        _sequence++;
        HideAndGiveKeyboardBack();
    }

    private void HideAndGiveKeyboardBack()
    {
        // Only when this window has the keyboard: a pilot who has moved on to another window
        // must not be pulled out of it.
        bool hadKeyboard = Visible && IsHandleCreated && WindowForeground.IsForeground(Handle);
        IntPtr previous = _previousForeground;
        _previousForeground = IntPtr.Zero;
        if (Visible) Hide();
        if (hadKeyboard) WindowForeground.Restore(previous);
    }

    // ── Building ─────────────────────────────────────────────────────────────────────────

    private void Rebuild(GsxDialog dialog)
    {
        SuspendLayout();
        _layout.SuspendLayout();
        try
        {
            var old = _layout.Controls.Cast<Control>().ToArray();
            _layout.Controls.Clear();
            foreach (var control in old) control.Dispose();
            _layout.RowStyles.Clear();
            _layout.RowCount = 0;
            _inputBoxes.Clear();
            _choiceList = null;
            _progressBox = null;

            Text = dialog.Caption;

            AddRow(NewLabel("Message"), SizeType.AutoSize);
            _messageBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                AccessibleName = "Message",
                Text = WindowsLines(dialog.Text),
            };
            AddRow(_messageBox, SizeType.Percent, 100f);

            if (dialog.Choices.Count > 0)
            {
                AddRow(NewLabel("Choices"), SizeType.AutoSize);
                _choiceList = new MSFSBlindAssist.Controls.FirstLetterListBox
                {
                    Dock = DockStyle.Fill,
                    IntegralHeight = false,
                    AccessibleName = "Choices",
                };
                foreach (var choice in dialog.Choices) _choiceList.Items.Add(GsxDialogSpeech.OneLine(choice.Text));
                _choiceList.SelectedIndex = dialog.SelectedChoiceIndex;
                // A letter on its way to the simulator must not jump the selection (list boxes
                // search by typed letter). Arrow keys still move it, and the reader says so.
                _choiceList.KeyPress += (_, e) => e.Handled = true;
                int rows = Math.Min(dialog.Choices.Count, MaxVisibleChoices);
                AddRow(_choiceList, SizeType.Absolute, rows * _choiceList.ItemHeight + 8);
            }

            foreach (var input in dialog.Inputs)
            {
                string label = GsxDialogSpeech.InputLabel(input);
                AddRow(NewLabel(label), SizeType.AutoSize);
                var box = new TextBox
                {
                    Dock = DockStyle.Fill,
                    AccessibleName = label,
                    Text = input.Value,
                };
                _inputBoxes.Add(box);
                AddRow(box, SizeType.AutoSize);
            }

            if (dialog.ProgressPercent is int percent)
            {
                AddRow(NewLabel("Progress"), SizeType.AutoSize);
                // A read-only text box, not a label or a progress bar: it is in the tab order
                // and reads as plain text (VAT-13).
                _progressBox = new TextBox
                {
                    Dock = DockStyle.Fill,
                    ReadOnly = true,
                    AccessibleName = "Progress",
                    Text = GsxDialogSpeech.PercentText(percent),
                };
                AddRow(_progressBox, SizeType.AutoSize);
            }

            if (dialog.Buttons.Count > 0)
            {
                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = true,
                };
                foreach (var button in dialog.Buttons)
                {
                    var answerButton = new Button
                    {
                        // GSX's own label and nothing else: no AccessibleName to shadow it, and
                        // no mnemonic, so "&" in a label is a character and Alt+letter is nothing.
                        Text = GsxDialogSpeech.ButtonLabel(button),
                        UseMnemonic = false,
                        AutoSize = true,
                        AutoSizeMode = AutoSizeMode.GrowAndShrink,
                        MinimumSize = new Size(88, 28),
                        Margin = new Padding(0, 8, 8, 0),
                    };
                    string answerName = button.Answer;
                    answerButton.Click += (_, _) => OnAnswerPressed(answerName);
                    buttons.Controls.Add(answerButton);
                }
                AddRow(buttons, SizeType.AutoSize);
            }

            // Tab order is the order the rows were added in.
            for (int i = 0; i < _layout.Controls.Count; i++) _layout.Controls[i].TabIndex = i;
        }
        finally
        {
            _layout.ResumeLayout(performLayout: true);
            ResumeLayout(performLayout: true);
        }
    }

    private void AddRow(Control control, SizeType sizeType, float size = 0f)
    {
        _layout.RowCount++;
        _layout.RowStyles.Add(new RowStyle(sizeType, size));
        _layout.Controls.Add(control, 0, _layout.RowCount - 1);
    }

    // For someone looking at the screen; the controls carry their own accessible names.
    private static Label NewLabel(string text) => new()
    {
        Text = text,
        UseMnemonic = false,
        AutoSize = true,
        Margin = new Padding(0, 6, 0, 2),
    };

    private static string WindowsLines(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");

    private static void SetTextIfChanged(TextBox? box, string text)
    {
        if (box is not null && !string.Equals(box.Text, text, StringComparison.Ordinal)) box.Text = text;
    }

    // ── Focus and speech ─────────────────────────────────────────────────────────────────

    // GDLG-5: the choice list, else the first text field, else the message. Never a button.
    private Control? FirstControl => (Control?)_choiceList ?? (_inputBoxes.Count > 0 ? _inputBoxes[0] : _messageBox);

    private void FocusFirstControl()
    {
        var first = FirstControl;
        if (first is null) return;
        ActiveControl = first;
        first.Focus();
        if (first is TextBox box)
        {
            // No selection: the reader then reads the field's text instead of "selected", and
            // a stray key adds to GSX's default instead of replacing it.
            box.SelectionStart = ReferenceEquals(box, _messageBox) ? 0 : box.TextLength;
            box.SelectionLength = 0;
        }
    }

    private async Task SpeakOnceInFrontAsync(GsxDialog dialog, int sequence)
    {
        try
        {
            await Task.Delay(ForegroundCheckMs);
            if (MovedOn(sequence)) return;

            bool inFront = WindowForeground.IsForeground(Handle);
            string outcome = "in front";
            if (!inFront)
            {
                // Windows can refuse a background program the foreground. One stronger try.
                await WindowForeground.TryForceAsync(Handle);
                if (MovedOn(sequence)) return;
                await Task.Delay(ForceSettleMs);
                if (MovedOn(sequence)) return;
                inFront = WindowForeground.IsForeground(Handle);
                if (inFront) FocusFirstControl();
                outcome = inFront ? "in front after the stronger try" : "refused, spoken in full instead";
            }
            // The pilot cannot see which it was, and the technique is not measured on every
            // setup: the log has to say.
            Log.Debug("GsxDialog", $"Dialog {dialog.Number} window: {outcome}");

            if (!inFront)
            {
                // The reader says nothing about a window behind the simulator: say all of it.
                _announcer.Announce(dialog.Kind == GsxDialogKind.Progress
                    ? GsxDialogSpeech.Progress(dialog)
                    : GsxDialogSpeech.Full(dialog));
                return;
            }

            // In front: the reader says the title and the focused control. The message is added,
            // less what the reader has just read of it as that control (CORE-7).
            string message = MessageTheReaderLeftOut(dialog);
            if (message.Length > 0) _announcer.Announce(message);
        }
        catch (Exception ex)
        {
            Log.Debug("GsxDialog", $"Speaking the dialog failed: {ex.Message}");
        }
    }

    // With focus on the message box a screen reader reads the line the caret is on: the first
    // one as the box shows it, wrapped. The pilot has heard that much; what follows it is
    // spoken, and nothing when the message is that one line. Not settled by ear with a screen
    // reader yet.
    private string MessageTheReaderLeftOut(GsxDialog dialog)
    {
        if (_messageBox is null || !ReferenceEquals(FirstControl, _messageBox) || !_messageBox.Focused)
            return GsxDialogSpeech.Message(dialog);
        return GsxDialogSpeech.MessageFrom(_messageBox.Text, _messageBox.GetFirstCharIndexFromLine(1));
    }

    private bool MovedOn(int sequence) => IsDisposed || Disposing || sequence != _sequence;

    // ── Answering ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GSX's page took the answer for <paramref name="dialog"/>, or may have, and a read made
    /// seconds later still shows it (<c>GsxDialogWatcher.AnswerNotTaken</c>): say that GSX has
    /// not acted on it, and take a second press. Never "failed": a progress bar's Cancel, or a
    /// busy GSX, acts late. Said with the window put away too: the pilot pressed a button and
    /// GSX still waits.
    /// </summary>
    public void AnswerNotTaken(GsxDialog dialog)
    {
        if (dialog is null || ShownDialog is not { } shown || !IsSameDialog(shown, dialog)) return;
        _answerLock.VerdictArrived();
        _announcer.Announce(GsxDialogSpeech.AnswerNotActedOn);
    }

    private async void OnAnswerPressed(string answerName)
    {
        var dialog = ShownDialog;
        // Not taken while an answer is on its way or GSX has not been seen to act on one.
        if (dialog is null || !_answerLock.TryBegin(out int ticket)) return;

        try
        {
            // GSX's own number of the selected row, not its position in the list.
            int? choice = _choiceList is { } list ? dialog.ChoiceIndexAt(list.SelectedIndex) : null;
            string[] values = _inputBoxes.Select(box => box.Text).ToArray();

            GsxDialogAnswerResult result;
            try { result = await _answer(dialog, answerName, choice, values); }
            catch (Exception ex)
            {
                Log.Debug("GsxDialog", $"Answering failed: {ex.Message}");
                result = GsxDialogAnswerResult.Failed;
            }
            if (IsDisposed || Disposing) return;

            // The result is this dialog's whether the window is on screen or was put away
            // meanwhile. For a dialog closed or replaced meanwhile the watcher has spoken.
            switch (_answerLock.Complete(ticket, result))
            {
                case GsxDialogAnswerFollowUp.AwaitVerdict:
                    // Nothing is said (CORE-7): the window closes when GSX takes the dialog
                    // down, and GSX's next menu or status speaks for itself. Whether GSX acted
                    // is not a timer's to say (GDLG-11). Measured 2026-12-09, the read after an
                    // answer can hang while GSX takes its page down, and "Could not answer" was
                    // then said over an answer that had worked. Only the watcher's read of the
                    // page says it (AnswerNotTaken), and that frees the buttons. This wait is
                    // for reads that keep failing: no verdict comes, and the buttons must not
                    // stay locked.
                    await Task.Delay(GsxDialogAnswerLock.UnlockWithoutVerdictMs);
                    _answerLock.Release(ticket);
                    break;
                case GsxDialogAnswerFollowUp.SayGone:
                    // The window follows the next poll: it closes, or is rebuilt for the new dialog.
                    _announcer.Announce(GsxDialogSpeech.AnswerGone);
                    break;
                case GsxDialogAnswerFollowUp.SayFailed:
                    _announcer.Announce(GsxDialogSpeech.AnswerFailed);
                    break;
            }
        }
        catch (Exception ex)
        {
            _answerLock.Release(ticket);
            Log.Debug("GsxDialog", $"Answer handling failed: {ex.Message}");
        }
    }
}
