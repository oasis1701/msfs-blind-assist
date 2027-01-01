using System.ComponentModel;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Forms;

/// <summary>A button text as the screen reader should name it.</summary>
public static class MnemonicLabel
{
    private static readonly System.Text.RegularExpressions.Regex BracketedLetter =
        new(@"\s*\(&\w\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The text without its mnemonic: a letter in brackets added only to carry it ("AT (&amp;U)", the Windows convention
    /// for a letter not in the name) is dropped whole, since the screen reader says the shortcut itself ("Alt+U") and
    /// the bracket said the letter twice; any other ampersand is removed.
    /// </summary>
    public static string Spoken(string text) => BracketedLetter.Replace(text, "").Replace("&", "");
}

/// <summary>
/// Definition for a toggle button in a value input dialog.
/// </summary>
public record ToggleButtonDef(
    string Label,
    Func<string> GetCurrentState,
    Action OnPressed
)
{
    /// <summary>
    /// Optional enable gate, polled by windows that refresh their buttons from live
    /// state. Null means always enabled. The PMDG autopilot window uses it to disable
    /// stateful toggles while the CDA snapshot is missing — a toggle press computes
    /// its flip target from the current state, which is unreadable until then.
    /// </summary>
    public Func<bool>? IsEnabled { get; init; }

    /// <summary>
    /// Optional, asked just before the post-press state announce: true SUPPRESSES it. For a press
    /// the aircraft REFUSED — the dialog's announce is an interrupting <c>AnnounceImmediate</c>
    /// fired 1.2 s later, so it truncated the refusal the action itself had queued, and the label
    /// is the redundant half (the screen reader already read the control when it was pressed).
    /// Null, the default, announces exactly as before.
    /// </summary>
    public Func<bool>? SuppressStateAnnounce { get; init; }

    /// <summary>
    /// False for a button whose press must never wait on the typed box, in a window with
    /// <see cref="ValueInputForm.ApplyTypedValueBeforeButtons"/>: it is pressed as it is, the box neither set nor
    /// validated. For a button that changes what the box accepts, so a refused value cannot block the very button
    /// the refusal points to (the C680's Speed Units, 2026-12-10: "change Speed Units first" was repeated on Alt+U).
    /// True, the default, sets the typed value first as before.
    /// </summary>
    public bool AppliesTypedValueFirst { get; init; } = true;
}

public partial class ValueInputForm : Form
    {
        // Windows API declarations for focus management
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private TextBox valueTextBox = null!;
        private Label titleLabel = null!;
        private Label rangeLabel = null!;
        private Button cancelButton = null!;

        public string InputValue { get; private set; } = null!;
        public bool IsValidInput { get; private set; }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowCancelButton { get; set; } = true;

        /// <summary>
        /// Opt-in, for a window in callback mode (onValueSet) with mode buttons: a button press first sets
        /// a value typed into the box and not yet set, as Enter would, then presses the button. So "type 15000, Alt+L"
        /// sets the altitude and then the level change, where the pilot would otherwise have to remember Enter first.
        /// A typed value that does not validate is said and the press is refused; a value already set (Enter, or an
        /// earlier button) is not set again. Default false: every other window is unchanged. The C680's target windows use it.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ApplyTypedValueBeforeButtons { get; set; }

        // The box text last set through onValueSet, so a button press does not set the same value twice.
        private string? _lastAppliedText;

        private readonly ScreenReaderAnnouncer announcer;
        private readonly string parameterType;
        private readonly Func<string, (bool isValid, string message)> validator;
        private readonly Action<string>? onValueSet;
        private readonly IntPtr previousWindow;
        private readonly List<ToggleButtonDef> _toggleDefs;
        private readonly List<Button> _toggleButtons = new();
        private System.Windows.Forms.Timer? _toggleRefreshTimer;
        private readonly Func<bool>? _inputEnabledCheck;
        private bool? _lastInputEnabledState;

        public ValueInputForm(string title, string parameterType, string rangeText,
            ScreenReaderAnnouncer announcer, Func<string, (bool, string)> validator)
            : this(title, parameterType, rangeText, announcer, validator, new List<ToggleButtonDef>(), null)
        {
        }

        public ValueInputForm(string title, string parameterType, string rangeText,
            ScreenReaderAnnouncer announcer, Func<string, (bool, string)> validator,
            List<ToggleButtonDef> toggles, Action<string>? onValueSet = null,
            Func<bool>? inputEnabledCheck = null)
        {
            previousWindow = GetForegroundWindow();
            this.announcer = announcer;
            this.parameterType = parameterType;
            this.validator = validator;
            this.onValueSet = onValueSet;
            _toggleDefs = toggles;
            _inputEnabledCheck = inputEnabledCheck;

            InitializeComponent(title, rangeText);
            SetupAccessibility();
            if (_toggleDefs.Count > 0)
            {
                _toggleRefreshTimer = new System.Windows.Forms.Timer { Interval = 400 };
                _toggleRefreshTimer.Tick += (_, _) => RefreshToggleLabels();
                _toggleRefreshTimer.Start();
                FormClosed += (_, _) =>
                {
                    _toggleRefreshTimer?.Stop();
                    _toggleRefreshTimer?.Dispose();
                    _toggleRefreshTimer = null;
                };
            }
        }

        private void InitializeComponent(string title, string rangeText)
        {
            int toggleOffset = _toggleDefs.Count * 35;

            Text = title;
            Size = new Size(350, 200 + toggleOffset);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            titleLabel = new Label
            {
                Text = title,
                Location = new Point(20, 20),
                Size = new Size(300, 20),
                Font = new Font(Font, FontStyle.Bold),
                AccessibleName = title
            };

            rangeLabel = new Label
            {
                Text = $"Range: {rangeText}",
                Location = new Point(20, 45),
                Size = new Size(300, 20),
                AccessibleName = $"Valid range: {rangeText}"
            };

            // Text box gets TabIndex 0 (first focus target)
            int tabIdx = 0;

            valueTextBox = new TextBox
            {
                Location = new Point(20, 75 + toggleOffset),
                Size = new Size(150, 25),
                AccessibleName = $"{parameterType} value",
                AccessibleDescription = $"Enter {parameterType} value and press Enter to set",
                TabIndex = tabIdx++
            };
            valueTextBox.KeyDown += ValueTextBox_KeyDown;

            // Toggle buttons
            int toggleY = 70;
            foreach (var def in _toggleDefs)
            {
                string state = def.GetCurrentState();
                string label = string.IsNullOrEmpty(state) ? def.Label : $"{def.Label}: {state}";
                string accessLabel = MnemonicLabel.Spoken(label);
                var btn = new Button
                {
                    Text = label,
                    Location = new Point(20, toggleY),
                    Size = new Size(295, 28),
                    AccessibleName = accessLabel,
                    TabIndex = tabIdx++,
                    FlatStyle = FlatStyle.Standard
                };

                var capturedDef = def;
                var capturedBtn = btn;
                btn.Click += (_, _) =>
                {
                    if (ApplyTypedValueBeforeButtons && capturedDef.AppliesTypedValueFirst && !ApplyPendingValue()) return;
                    capturedDef.OnPressed();
                    // Wait for sim to process, then update ALL toggle buttons
                    Task.Delay(1200).ContinueWith(_ =>
                    {
                        // try/catch closes the TOCTOU window: the form can be disposed between the
                        // IsHandleCreated check and Invoke, which would throw on this threadpool
                        // continuation as an unobserved task exception.
                        try
                        {
                            if (capturedBtn.IsDisposed || !capturedBtn.IsHandleCreated) return;
                            capturedBtn.Invoke(() =>
                            {
                                // Update all buttons — pressing one toggle can affect others
                                for (int j = 0; j < _toggleButtons.Count; j++)
                                {
                                    var b = _toggleButtons[j];
                                    var d = _toggleDefs[j];
                                    string s = d.GetCurrentState();
                                    string lbl = string.IsNullOrEmpty(s) ? d.Label : $"{d.Label}: {s}";
                                    b.Text = lbl;
                                    b.AccessibleName = MnemonicLabel.Spoken(lbl);
                                }
                                UpdateInputEnabled();
                                // Announce the pressed button's new state — unless the action
                                // refused. This is an INTERRUPTING announce 1.2 s after the press,
                                // so on a refused press it cut off the refusal the action itself
                                // had queued; the label is the redundant half, since the screen
                                // reader already read the control when it was pressed.
                                if (capturedDef.SuppressStateAnnounce?.Invoke() == true) return;
                                string newState = capturedDef.GetCurrentState();
                                string announceLabel = MnemonicLabel.Spoken(capturedDef.Label);
                                if (string.IsNullOrEmpty(newState))
                                    announcer.AnnounceImmediate(announceLabel);
                                else
                                    announcer.AnnounceImmediate($"{announceLabel} {newState}");
                            });
                        }
                        catch (ObjectDisposedException) { }
                        catch (InvalidOperationException) { }
                    });
                };

                _toggleButtons.Add(btn);
                toggleY += 35;
            }

            // No Set button: Enter in the box sets the value (ValueTextBox_KeyDown).
            cancelButton = new Button
            {
                Text = "Cancel",
                Location = new Point(255, 105 + toggleOffset),
                Size = new Size(60, 30),
                DialogResult = DialogResult.Cancel,
                AccessibleName = "Cancel",
                TabIndex = tabIdx++
            };

            Controls.Add(titleLabel);
            Controls.Add(rangeLabel);
            foreach (var btn in _toggleButtons)
                Controls.Add(btn);
            Controls.Add(valueTextBox);
            Controls.Add(cancelButton);

            CancelButton = cancelButton;
        }

        // Idempotent: only mutates control state when the gate flips. Safe to
        // call every timer tick. The 1200 ms post-click refresh missed the
        // state change when the sim took longer than that to commit (the
        // PMDG NG3 broadcast plus AP-side animation can exceed 1200 ms for
        // some MCP modes — e.g. 737 V/S), leaving the textbox stuck read-only
        // even after the engage button's label correctly flipped to "Engaged"
        // via the 400 ms label-refresh timer. Running this check on the same
        // timer keeps both in sync.
        private void UpdateInputEnabled()
        {
            if (_inputEnabledCheck == null) return;
            bool enabled = _inputEnabledCheck();
            if (_lastInputEnabledState == enabled) return;
            _lastInputEnabledState = enabled;
            valueTextBox.ReadOnly = !enabled;
            valueTextBox.AccessibleDescription = enabled
                ? $"Enter {parameterType} value and press Enter to set"
                : $"Engage mode first to enter a value";
        }

        // Keeps every toggle button's label AND the input-enabled gate in sync
        // with live mode state while the dialog is open. Pressing one mode can
        // change others (e.g. LNAV drops Heading Select), the AP can change
        // modes on its own, and on the 737 V/S engagement can take longer than
        // the click handler's 1200 ms one-shot refresh window. Updates only on
        // change to avoid screen-reader churn. Never announces — that stays in
        // the click handler for the button the user actually pressed.
        private void RefreshToggleLabels()
        {
            for (int j = 0; j < _toggleButtons.Count; j++)
            {
                var b = _toggleButtons[j];
                var d = _toggleDefs[j];
                string s = d.GetCurrentState();
                string lbl = string.IsNullOrEmpty(s) ? d.Label : $"{d.Label}: {s}";
                if (b.Text != lbl)
                {
                    b.Text = lbl;
                    b.AccessibleName = MnemonicLabel.Spoken(lbl);
                }
            }
            UpdateInputEnabled();
        }

        private void SetupAccessibility()
        {
            Load += (sender, e) =>
            {
                if (!ShowCancelButton)
                {
                    cancelButton.Visible = false;
                    CancelButton = null;
                }
                BringToFront();
                Activate();
                TopMost = true;
                TopMost = false;
                valueTextBox.Focus();
                UpdateInputEnabled();
            };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                if (previousWindow != IntPtr.Zero)
                    SetForegroundWindow(previousWindow);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ValueTextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                // With no Set button as the form's AcceptButton, Enter reaches the box itself;
                // SuppressKeyPress stops the edit control's ding.
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (_inputEnabledCheck == null || _inputEnabledCheck())
                    SetValue();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = DialogResult.Cancel;
                Close();

                // Restore focus to the previous window (likely the simulator)
                if (previousWindow != IntPtr.Zero)
                {
                    SetForegroundWindow(previousWindow);
                }
            }
        }

        /// <summary>
        /// <see cref="ApplyTypedValueBeforeButtons"/>: sets the box's value when it holds one not yet set. False when
        /// the typed value does not validate (said, the box focused): the button is then not pressed.
        /// </summary>
        private bool ApplyPendingValue()
        {
            if (onValueSet == null) return true;
            if (_inputEnabledCheck != null && !_inputEnabledCheck()) return true;
            string input = valueTextBox.Text.Trim();
            if (input.Length == 0 || input == _lastAppliedText) return true;
            var result = validator(input);
            if (!result.isValid)
            {
                announcer.AnnounceImmediate(result.message);
                valueTextBox.Focus();
                valueTextBox.SelectAll();
                return false;
            }
            InputValue = input;
            IsValidInput = true;
            _lastAppliedText = input;
            onValueSet(input);
            return true;
        }

        private void SetValue()
        {
            string input = valueTextBox.Text.Trim();

            if (string.IsNullOrEmpty(input))
            {
                announcer.AnnounceImmediate("Please enter a value");
                valueTextBox.Focus();
                return;
            }

            var validationResult = validator(input);

            if (validationResult.isValid)
            {
                InputValue = input;
                IsValidInput = true;

                if (onValueSet != null)
                {
                    // Callback mode: send value immediately, stay open for more input
                    _lastAppliedText = input;
                    onValueSet(input);
                    valueTextBox.SelectAll();
                    valueTextBox.Focus();
                }
                else
                {
                    // Legacy mode: close dialog, caller reads InputValue
                    DialogResult = DialogResult.OK;
                    Close();

                    if (previousWindow != IntPtr.Zero)
                    {
                        SetForegroundWindow(previousWindow);
                    }
                }
            }
            else
            {
                announcer.AnnounceImmediate(validationResult.message);
                valueTextBox.Focus();
                valueTextBox.SelectAll();
            }
        }
}
