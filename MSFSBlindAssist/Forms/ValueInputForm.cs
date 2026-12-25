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
    /// Optional: the field this button belongs to (0 the main box, 1.. an extra field), for a
    /// window with extra fields. It sits on that field's row after its Set button, and comes
    /// straight after that Set in the tab order: the DA40's Ctrl+N puts Swap NAV 1 beside the
    /// NAV 1 box. Null, the default, keeps the button in the block above the main box.
    /// </summary>
    public int? Field { get; init; }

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
        /// False for a window of buttons only, with nothing to type: the value box and the range
        /// line are hidden and focus starts on the first button. The DA40's Ctrl+P window read
        /// "nothing value, edit, Enter nothing value and press Enter to set" (2026-10-27).
        /// Default true, so every other window is unchanged.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowValueField { get; set; } = true;

        /// <summary>
        /// Opt-in, for a one-field window in callback mode (onValueSet) with mode buttons: a button press first sets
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
        /// <summary>
        /// An ADDITIONAL labelled entry beside the main one.
        ///
        /// ⚠️ ADDITIVE BY CONSTRUCTION. With no extra fields the offset is zero and every
        /// control keeps the exact position, tab index and accessible name it had, so a
        /// dialog that does not ask for extras is unchanged for every other aircraft. That
        /// is the whole reason this lives here rather than in a DA40-local fork of the form.
        ///
        /// It exists because a dialog can genuinely be about TWO numbers: the DA40 has two
        /// altimeters on two independent transports, and Ctrl+B setting them to one shared
        /// value could never express "they disagree", which is the state a standby exists
        /// to reveal.
        /// </summary>
        public sealed class ExtraFieldDef
        {
            /// <summary>Spoken and shown. Becomes the field's AccessibleName.</summary>
            public string Label { get; init; } = "";
            /// <summary>Pre-filled and selected, so overtyping replaces it.</summary>
            public string InitialValue { get; init; } = "";
            /// <summary>Falls back to the main validator when null.</summary>
            public Func<string, (bool isValid, string message)>? Validator { get; init; }
        }

        /// <summary>
        /// Pre-fills the MAIN box, applied on Load and selected so overtyping replaces it.
        /// Set after construction; empty leaves the box blank exactly as before.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string InitialValue { get; set; } = "";

        /// <summary>What the extra fields held when Set was pressed, in declaration order.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IReadOnlyList<string> ExtraValues => _extraValues;

        private readonly List<ExtraFieldDef> _extraDefs;
        private readonly List<Button> _extraButtons = new();
        private Button? mainSetButton;
        private Button? okButton;

        /// <summary>
        /// Which field the pilot asked to write: -1 for all of them (the "Set all" button
        /// or Enter), 0 for the main box, 1..n for an extra. The caller applies only that
        /// one, which is what makes the two altimeters settable independently.
        /// </summary>
        public int SetFieldIndex { get; private set; } = -1;
        private readonly List<TextBox> _extraBoxes = new();
        private readonly List<Label> _extraLabels = new();
        private readonly List<string> _extraValues = new();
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

        /// <summary>The two-field shape: a main value plus one or more labelled extras.</summary>
        public ValueInputForm(string title, string parameterType, string rangeText,
            ScreenReaderAnnouncer announcer, Func<string, (bool, string)> validator,
            List<ExtraFieldDef> extraFields)
            : this(title, parameterType, rangeText, announcer, validator,
                   new List<ToggleButtonDef>(), null, null, extraFields)
        {
        }

        public ValueInputForm(string title, string parameterType, string rangeText,
            ScreenReaderAnnouncer announcer, Func<string, (bool, string)> validator,
            List<ToggleButtonDef> toggles, Action<string>? onValueSet = null,
            Func<bool>? inputEnabledCheck = null,
            List<ExtraFieldDef>? extraFields = null)
        {
            _extraDefs = extraFields ?? new List<ExtraFieldDef>();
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
            // Only the block above the main box takes rows; a field's own button sits on that
            // field's row and widens the window instead.
            int toggleOffset = _toggleDefs.Count(d => d.Field == null) * 35;
            int fieldButtonColumns = _toggleDefs.Where(d => d.Field != null)
                .GroupBy(d => d.Field).Select(g => g.Count()).DefaultIfEmpty(0).Max();

            Text = title;
            Size = new Size(350 + fieldButtonColumns * FieldButtonStep, 200 + toggleOffset + _extraDefs.Count * 48);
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

            // A window with extra fields gives the main box its own Set button, straight after
            // it in the tab order (it used to come after every extra field's).
            if (_extraDefs.Count > 0)
            {
                mainSetButton = new Button
                {
                    Text = "Set",
                    Location = new Point(185, 105 + toggleOffset - 20),
                    Size = new Size(60, 25),
                    AccessibleName = $"Set {parameterType}",
                    TabIndex = tabIdx++
                };
                mainSetButton.Click += (_, _) => SetOneField(0);
            }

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
                if (def.Field == null) toggleY += 35;   // a field's button is placed with its field below
            }

            // Each extra field is a label above its box, stacked under the main one. The
            // MAIN box keeps its position, so an extras-free dialog is pixel-identical.
            int extraY = 105 + toggleOffset;
            foreach (var ef in _extraDefs)
            {
                var lbl = new Label
                {
                    Text = ef.Label,
                    Location = new Point(20, extraY),
                    Size = new Size(300, 18),
                    AccessibleName = ef.Label
                };
                var box = new TextBox
                {
                    Text = ef.InitialValue,
                    Location = new Point(20, extraY + 20),
                    Size = new Size(150, 25),
                    AccessibleName = $"{ef.Label} value",
                    AccessibleDescription = $"Enter {ef.Label} and press Enter to set",
                    TabIndex = tabIdx++
                };
                int field = _extraBoxes.Count + 1;
                box.KeyDown += (_, e) => FieldKeyDown(e, field);
                box.GotFocus += (_, _) => box.SelectAll();

                // ⚠️ ONE BUTTON FOR TWO FIELDS READ AS A BUTTON FOR ONE OF THEM. The shared
                // "Set" is named after the MAIN parameter, so a two-field dialog announced
                // "Set Main altimeter setting" - a button that in fact wrote BOTH. Reported
                // from the cockpit as "there is only a set main button, there's no set
                // standby button, and you can't set them individually".
                //
                // Each extra field now carries its own button, named for the field it
                // writes, and the shared one is renamed below to say it does all of them.
                // Additive: a dialog with no extras gets neither change and stays
                // pixel-identical.
                int mine = _extraBoxes.Count;
                var setBtn = new Button
                {
                    Text = "Set",
                    Location = new Point(185, extraY + 20),
                    Size = new Size(60, 25),
                    AccessibleName = $"Set {ef.Label}",
                    TabIndex = tabIdx++
                };
                setBtn.Click += (_, _) => SetOneField(mine + 1);

                _extraLabels.Add(lbl);
                _extraBoxes.Add(box);
                _extraButtons.Add(setBtn);
                extraY += 48;
            }
            int extraOffset = _extraDefs.Count * 48;

            // No Set button on a one-field window: Enter in the box sets the value
            // (ValueTextBox_KeyDown). ⚠️ A window with extra fields (the DA40's main and
            // standby altimeters) keeps its per-field Set buttons and "Set all": they are the
            // only way to set one field alone (#317's own note for #242).
            if (_extraDefs.Count > 0)
            {
                okButton = new Button
                {
                    Text = "Set all",
                    Location = new Point(185, 105 + toggleOffset + extraOffset),
                    Size = new Size(80, 30),
                    // Naming it after the MAIN parameter was the defect: it writes every field.
                    AccessibleName = "Set all fields",
                    TabIndex = tabIdx++
                };
                okButton.Click += OkButton_Click;
            }

            cancelButton = new Button
            {
                Text = "Cancel",
                Location = new Point(255, 105 + toggleOffset + extraOffset),
                Size = new Size(60, 30),
                DialogResult = DialogResult.Cancel,
                AccessibleName = "Cancel",
                TabIndex = tabIdx++
            };

            if (fieldButtonColumns > 0) PlaceFieldButtons();

            Controls.Add(titleLabel);
            Controls.Add(rangeLabel);
            foreach (var btn in _toggleButtons)
                Controls.Add(btn);
            Controls.Add(valueTextBox);
            if (mainSetButton != null) Controls.Add(mainSetButton);
            foreach (var l in _extraLabels) Controls.Add(l);
            foreach (var b in _extraBoxes) Controls.Add(b);
            foreach (var b in _extraButtons) Controls.Add(b);
            if (okButton != null) Controls.Add(okButton);
            Controls.Add(cancelButton);

            CancelButton = cancelButton;
        }

        /// <summary>Horizontal room one field button takes beside a Set button.</summary>
        private const int FieldButtonStep = 125;

        /// <summary>
        /// Puts each button with a <see cref="ToggleButtonDef.Field"/> on its field's row, after
        /// that field's Set button, and renumbers the tab order to match the screen: each box,
        /// its Set, its own buttons; then the block buttons, then Set all and Cancel. Runs only
        /// when such a button exists, so every other window keeps its layout and order.
        /// </summary>
        private void PlaceFieldButtons()
        {
            var setButtons = new List<Button?> { mainSetButton };
            setButtons.AddRange(_extraButtons);

            List<Button> ButtonsOf(int field)
            {
                var mine = new List<Button>();
                for (int j = 0; j < _toggleDefs.Count; j++)
                    if (_toggleDefs[j].Field == field) mine.Add(_toggleButtons[j]);
                return mine;
            }

            var order = new List<Control>();
            for (int field = 0; field < setButtons.Count; field++)
            {
                var set = setButtons[field];
                order.Add(field == 0 ? valueTextBox : _extraBoxes[field - 1]);
                if (set == null) continue;
                order.Add(set);
                var mine = ButtonsOf(field);
                for (int k = 0; k < mine.Count; k++)
                {
                    mine[k].Location = new Point(set.Right + 10 + k * FieldButtonStep, set.Top);
                    mine[k].Size = new Size(FieldButtonStep - 10, set.Height);
                    order.Add(mine[k]);
                }
            }
            for (int j = 0; j < _toggleDefs.Count; j++)
                if (!order.Contains(_toggleButtons[j])) order.Add(_toggleButtons[j]);
            if (okButton != null) order.Add(okButton);
            order.Add(cancelButton);

            for (int i = 0; i < order.Count; i++) order[i].TabIndex = i;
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
                if (!ShowValueField)
                {
                    valueTextBox.Visible = false;
                    rangeLabel.Visible = false;
                    if (_toggleButtons.Count > 0) _toggleButtons[0].Focus();
                    return;
                }
                if (!string.IsNullOrEmpty(InitialValue))
                {
                    valueTextBox.Text = InitialValue;
                    valueTextBox.SelectAll();
                }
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
            => FieldKeyDown(e, _extraDefs.Count > 0 ? 0 : -1);

        /// <summary>
        /// Enter sets the field it was pressed in: <paramref name="field"/> 0 is the main box,
        /// 1..n an extra one, -1 the one-field window's single value (unchanged behaviour).
        ///
        /// ⚠️ ENTER IN THE STANDBY BOX USED TO WRITE BOTH ALTIMETERS. It ran the "Set all" path,
        /// and every box is pre-filled with its own altimeter's current value rounded to
        /// hundredths of an inch, so setting the standby also rewrote the main one (a G1000 on
        /// 1012 hPa, 29.884, was nudged to 29.88). "Set all" is the button for both.
        /// </summary>
        private void FieldKeyDown(KeyEventArgs e, int field)
        {
            if (e.KeyCode == Keys.Enter)
            {
                // With no Set button as the form's AcceptButton, Enter reaches the box itself;
                // SuppressKeyPress stops the edit control's ding.
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (_inputEnabledCheck == null || _inputEnabledCheck())
                {
                    if (field < 0) SetValue();
                    else SetOneField(field);
                }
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
            if (!ShowValueField || onValueSet == null || _extraDefs.Count > 0) return true;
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

        private void OkButton_Click(object? sender, EventArgs e)
        {
            SetFieldIndex = -1;      // every field, which is what "Set all" says it does
            SetValue();
        }

        /// <summary>
        /// Write ONE field and nothing else. Validates only that field - the all-fields
        /// path deliberately validates every box before sending anything, because a partial
        /// write there would leave two altimeters differently set for a reason the pilot
        /// never asked for; here the pilot has asked for exactly one, so the others are not
        /// their business and must not block them.
        /// </summary>
        private void SetOneField(int index)
        {
            var box = index == 0 ? valueTextBox : _extraBoxes[index - 1];
            var check = index == 0 ? validator : (_extraDefs[index - 1].Validator ?? validator);
            string label = index == 0 ? parameterType : _extraDefs[index - 1].Label;

            string input = box.Text.Trim();
            if (string.IsNullOrEmpty(input))
            {
                announcer.AnnounceImmediate($"Please enter {label}");
                box.Focus();
                return;
            }

            var result = check(input);
            if (!result.isValid)
            {
                announcer.AnnounceImmediate(result.message);
                box.Focus();
                box.SelectAll();
                return;
            }

            SetFieldIndex = index;
            IsValidInput = true;
            // The main box's text either way. Left unset on a per-field Set of an EXTRA field,
            // it stayed null, and a caller parsing InputValue first gave up before reading the
            // field the pilot actually set (the DA40 standby altimeter's Set wrote nothing).
            InputValue = valueTextBox.Text.Trim();
            _extraValues.Clear();
            for (int i = 0; i < _extraBoxes.Count; i++) _extraValues.Add(_extraBoxes[i].Text.Trim());

            if (onValueSet != null)
            {
                // Callback mode, as in SetValue: the caller reads SetFieldIndex and the values,
                // and the window stays open (the DA40's Ctrl+N, set a standby, then swap it).
                onValueSet(InputValue);
                box.SelectAll();
                box.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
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

            // ⚠️ EVERY EXTRA FIELD IS VALIDATED BEFORE ANYTHING IS SENT, and focus is put on
            // the first one that fails. A dialog that writes one altimeter and then rejects
            // the other would leave the two set differently for a reason the pilot never
            // asked for - which is precisely the fault state this dialog exists to make
            // visible, so producing it by accident would be worse than useless.
            for (int i = 0; i < _extraBoxes.Count; i++)
            {
                string ev = _extraBoxes[i].Text.Trim();
                if (string.IsNullOrEmpty(ev))
                {
                    announcer.AnnounceImmediate($"Please enter {_extraDefs[i].Label}");
                    _extraBoxes[i].Focus();
                    return;
                }
                var r = (_extraDefs[i].Validator ?? validator)(ev);
                if (!r.isValid)
                {
                    announcer.AnnounceImmediate(r.message);
                    _extraBoxes[i].Focus();
                    _extraBoxes[i].SelectAll();
                    return;
                }
            }

            if (validationResult.isValid)
            {
                _extraValues.Clear();
                foreach (var b in _extraBoxes) _extraValues.Add(b.Text.Trim());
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
