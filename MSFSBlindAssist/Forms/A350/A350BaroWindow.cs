using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The A380's and the Fenix's Altimeter window on the A350 (input Ctrl+B): a Mode box (QNH or STD, both sides), a Unit box
/// (hectopascals or inches, both sides) and the value typed once for both sides and the ISIS as one entry, every target or
/// none (<see cref="IniBuildsA350Definition.PressBaroEntry"/>, in the sides' unit). The boxes act on a pick only, never on
/// opening, show the captain's side and follow the cockpit; every press or set is the EFIS panel's own row (the Unit box sets each
/// side's two-position unit selector). On STD the Unit box and the value field stay, unlike in those windows: the value typed
/// there is the knob's preset, and the unit selector is its own switch (the owner, 2026-12-21: "Keep them on STD";
/// docs/invariants/inibuilds-a350.md, under A350-13).
/// </summary>
public sealed class A350BaroWindow : A350FcuWindowBase
{
    private const string UnitRowLeft = "A350_EFIS_QNH_UNIT_SELECTOR_LEFT", UnitRowRight = "A350_EFIS_QNH_UNIT_SELECTOR_RIGHT";

    /// <summary>The unit selector's positions as measured on 2.0.0: 0 inches of mercury, 1 hectopascals.</summary>
    internal const double InchesPosition = 0, HectopascalsPosition = 1;
    private const string ModeRowLeft = "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH";
    private readonly ComboBox _mode, _unit;
    private readonly TextBox _qnh;
    // The cockpit lags a press by several frames: the 500 ms follow would snap a box back to the old state within this long.
    private DateTime _lastPickUtc = DateTime.MinValue;
    private readonly A350UnitPicker _unitPicks;

    /// <summary>The time the pilot's picks and the box's follow are stamped with; tests replace it.</summary>
    internal Func<DateTime> Now = () => DateTime.UtcNow;   // a field: a Form property would need designer serialization

    public A350BaroWindow(IniBuildsA350Definition aircraft, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
        : base(aircraft, simConnect, announcer)
    {
        Text = "A350 Altimeter";
        Size = new Size(420, 220);
        var modeLabel = new Label { Text = "Mode:", Location = new Point(20, 25), Size = new Size(50, 20) };
        _mode = new ComboBox
        {
            Location = new Point(75, 22), Size = new Size(80, 25), DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = 0,
            AccessibleName = "Baro Mode", AccessibleDescription = "Select QNH or STD mode, applies to both sides"
        };
        _mode.Items.AddRange(new object[] { "QNH", "STD" });
        var unitLabel = new Label { Text = "Unit:", Location = new Point(170, 25), Size = new Size(40, 20) };
        _unit = new ComboBox
        {
            Location = new Point(215, 22), Size = new Size(160, 25), DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = 1,
            AccessibleName = "Unit", AccessibleDescription = "Hectopascals or inches of mercury, both sides"
        };
        _unit.Items.AddRange(new object[] { "QNH (hPa)", "Inches (inHg)" });
        var valueLabel = new Label { Text = "Value:", Location = new Point(20, 70), Size = new Size(50, 20) };
        _qnh = new TextBox { Location = new Point(75, 67), Size = new Size(110, 25), TabIndex = 2, AccessibleName = "Altimeter value",
            AccessibleDescription = "Hectopascals (1013) or inches (29.92), in each side's unit. Enter sets both sides and the ISIS, or the captain's side when LINKED INSTR copies it." };
        _qnh.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            SubmitQnh(_qnh.Text, v => _ = aircraft.PressBaroEntry(v, simConnect, announcer), announcer.AnnounceImmediate);
            _qnh.SelectAll();
        };
        var close = new Button { Text = "Close", Location = new Point(130, 130), Size = new Size(140, 35), TabIndex = 3, AccessibleName = "Close" };
        close.Click += (s, e) => Close();
        Controls.AddRange(new Control[] { modeLabel, _mode, unitLabel, _unit, valueLabel, _qnh, close });
        CancelButton = close;
        Seed();
        // A pick only: seeding a box from the cockpit raises no commit, so opening presses nothing. The combo's own change
        // is said by the screen reader.
        _mode.SelectionChangeCommitted += (s, e) =>
        {
            _lastPickUtc = Now();
            A350BaroPicks.SetMode(_mode.SelectedIndex == 1, row => aircraft.PressRow(row, simConnect, announcer));
        };
        // Every set is decided from a fresh read, never the 1 Hz cache (final review I2, follow-up R17), and picks never run in
        // parallel: a screen reader user arrowing the closed box commits a pick on every arrow, so a pick made while one runs is
        // coalesced into one more run for the last pick (A350UnitPicker). An async void handler: whatever goes wrong under it is
        // logged and nothing is said, rather than a crash on the UI thread. The run's own "Baro unit not changed" is the one
        // confirmation of a pick the aircraft refuses: the row's "did not move" read-back is not run (re-review I-D1, [CORE-7]).
        _unitPicks = new A350UnitPicker(side => aircraft.BaroUnitInchesFreshAsync(side, simConnect),
            (side, inches) => aircraft.PressRow(side == 1 ? UnitRowLeft : UnitRowRight, simConnect, announcer, inches ? InchesPosition : HectopascalsPosition,
                movedReadBack: false),
            aircraft.Delay,
            aircraft.Clock, () => IsDisposed, announcer.AnnounceImmediate);
        _unit.SelectionChangeCommitted += async (s, e) =>
        {
            _lastPickUtc = Now();
            try
            {
                await _unitPicks.PickAsync(_unit.SelectedIndex == 1);
            }
            catch (Exception ex)
            {
                Log.Warn("A350", $"The altimeter window's unit pick failed: {ex.Message}");
            }
            // The settle time counts from the end of the last run (R18.1): a pick that only waited returns at once, the picker
            // still busy, and stamps nothing here.
            if (!_unitPicks.Busy) _lastPickUtc = Now();
        };
    }

    /// <summary>The QNH box's Enter: one entry for a number the pilot typed, the fleet's invalid-number words for anything else.</summary>
    internal static bool SubmitQnh(string text, Action<double> enter, Action<string> say)
    {
        if (!Utils.NumberParsing.TryParseTyped(text.Trim(), out double value))
        {
            say(InvalidNumber);
            return false;
        }
        enter(value);
        return true;
    }

    protected override void OnShownForm() => _qnh.Focus();

    protected override void RefreshStates()
    {
        base.RefreshStates();
        Seed();
    }

    private bool? SideInches(int side) =>
        A350BaroPicks.IsInches(aircraft.TryDescribeControlState(side == 1 ? UnitRowLeft : UnitRowRight, out var state) ? state : null);

    /// <summary>Shows the captain's side, no pick while it is unread; leaves the boxes alone just after the pilot's own pick (for
    /// a Unit pick, after its last run ended) and while either list is dropped down, and the Unit box while a pick runs.</summary>
    private void Seed()
    {
        if (!A350BaroPicks.MaySeed(_mode.DroppedDown || _unit.DroppedDown, Now() - _lastPickUtc)) return;
        bool? std = A350BaroPicks.IsStd(aircraft.TryDescribeControlState(ModeRowLeft, out var mode) ? mode : null);
        bool? inches = SideInches(1);
        int modeIndex = std is { } m ? (m ? 1 : 0) : -1, unitIndex = inches is { } i ? (i ? 1 : 0) : -1;
        if (_mode.SelectedIndex != modeIndex) _mode.SelectedIndex = modeIndex;
        // Never while a pick runs or waits (R18.1): the cache can show a superseded run's press, and the box would flip to a
        // value the pilot left. (Null while the constructor seeds, before the picker exists.)
        if (_unitPicks is { Busy: true }) return;
        if (_unit.SelectedIndex != unitIndex) _unit.SelectedIndex = unitIndex;
    }
}
