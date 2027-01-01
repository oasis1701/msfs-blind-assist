using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The ND with every function of it in one window (output Alt+N; plan 26, the owner: "the nd plus all its functions in one place"):
/// what the side's ND shows, its airport map (ANF), each name on the map and where it lies, and every control of its function panel
/// and of the menu a click opens (<see cref="A350NdPage"/>). Enter does on a line what the sighted pilot's click does there, with the
/// KCCU cursor brought to the ND: a tab, a button, a menu item, a name on the map (its menu: a stand's, a runway's, a taxiway's on the
/// landing runway with SET BTV EXIT). A field takes the box's text on the KCCU. After the list, as the Fenix's ND window: the text
/// box, the ND's mode and range (its own EFIS knobs), every EFIS button that changes it (<see cref="EfisKeys"/>, each the panel's own
/// row, labelled with its light), BTV in one step, then the side box. Ctrl plus an arrow drags the map; on PLAN it stays where it was
/// dragged. F5 reads now, Escape closes.
/// </summary>
public sealed class A350NdWindow : Form
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>How far one Ctrl+arrow drags the map, and from where (the middle of a closed map's rose).</summary>
    private const float DragPixels = 180, DragFromX = 404, DragFromY = 450;

    private readonly Func<int, A350DrawCapture?> _latest;
    private readonly Func<int, Task<A350DrawCapture?>> _drawNow;
    private readonly Func<int, bool> _isDark;
    private readonly A350NdInput _input;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Action<int, bool, double> _setKnob;
    private readonly Func<int, bool, double?> _knob;
    private readonly Action? _pressAutobrake;
    private readonly Func<Task<A350LandingExits?>>? _aircraftExits;
    private readonly Func<Task<A350ArrivalRunways?>>? _aircraftRunways;
    private readonly Func<int, A350DrawCapture?>? _pfdLatest;
    private readonly Func<int, Task<A350DrawCapture?>>? _pfdNow;
    private readonly Func<int, string?>? _said;
    private readonly Func<string?>? _crash, _refused;
    private readonly Func<bool>? _trackSelected, _aircraftGone;
    private readonly Func<A350NdBeams?>? _beams;
    private readonly DisplayListBox _list;
    private readonly TextBox _scratchpad, _btvStatus;
    private readonly ComboBox _side, _mode, _range, _exits, _runways;
    private readonly Button _readExits, _armExit, _clearBtv, _armRunway;
    private A350BtvArming.ExitsRead? _exitsRead;
    /// <summary>What the ND's exit row showed beside the distance in the Arm exit run going on (<see cref="A350BtvArming.ReadExitRow"/>).</summary>
    private string? _exitRowShows;

    /// <summary>The BTV EXIT AT field's line after Clear BTV's keys (<see cref="A350BtvArming.ClearedSentence"/>).</summary>
    private string? _exitLeft;
    private bool _arming;
    private IntPtr _previousWindow;
    private readonly A350FreshDraws _draws = new(() => Environment.TickCount64, (long)A350PfdMonitor.MaxAge.TotalMilliseconds);
    private int _actionGeneration;
    private readonly HashSet<string> _failures = new();
    private IReadOnlyList<MfdLine> _lines = Array.Empty<MfdLine>();
    private int _linesSide;
    private System.Windows.Forms.Timer? _timer;
    private bool _busy, _refreshAgain, _refreshAgainNow, _settingKnobs;

    private static readonly IReadOnlyList<string> Modes = A350BtvArming.ModeNames;
    private static readonly IReadOnlyList<string> Ranges = A350BtvArming.RangeNames;

    /// <param name="latest">A side's ND's latest own capture (plan v2-04 Task 5: its screen's records in its own coordinates, whichever
    /// unit and half shows it), null while there is none.</param>
    /// <param name="drawNow">A fresh own capture of a side's ND.</param>
    /// <param name="setKnob">Turns a side's ND mode (true) or range knob to a position, the EFIS panel's own row.</param>
    /// <param name="knob">A side's ND mode (true) or range knob as it stands, or null while unread.</param>
    /// <param name="pressAutobrake">Presses the A/BRK pushbutton, for BTV's arming (<see cref="A350BtvArming"/>).</param>
    /// <param name="aircraftExits">The landing runway's exits as the aircraft itself has them, read afresh, or null
    /// when it holds none: the exit list's source [A350-23].</param>
    /// <param name="pfdLatest">A side's PFD's latest own capture, which the FMA's autobrake word is read from (BTV); null while it is
    /// dark or shown nowhere.</param>
    /// <param name="pfdNow">A fresh own capture of a side's PFD, for BTV's checks.</param>
    /// <param name="said">Where a side's ND is, when not at home ("On the {unit} screen.", <see cref="A350DisplayFeed.Said"/>): the
    /// list's first line; or why nothing is drawn (its unit starting, no unit showing it).</param>
    /// <param name="crash">The aircraft's crash window's sentence while it shows (<see cref="A350DisplayFeed.Crash"/>): ahead of the rest.</param>
    /// <param name="refused">The display reader's refusal while it refuses the installed A350 (<see cref="A350DisplayFeed.Refused"/>):
    /// said in place of "not available yet".</param>
    /// <param name="trackSelected">Whether the FCU is in TRK/FPA now (L:INI_TRACK_FPA_STATE, the FCU's own selection; false while
    /// unread), asked at each read: the ND's selected mark then reads "Selected track" (the owner, 2026-12-20, check 25).</param>
    /// <param name="aircraftRunways">The runways of the flight plan's arrival airport as the aircraft itself has them, read
    /// afresh, or null when it holds none: the Landing runway box's list (<see cref="FillRunwaysAsync"/>).</param>
    /// <param name="aircraftGone">Whether another aircraft has taken this one's place: a run of the window's then presses nothing more.</param>
    /// <param name="beams">Where the ND's bars and bearing pointers stand (<see cref="A350NdBeams"/>), asked at each read.</param>
    public A350NdWindow(Func<int, A350DrawCapture?> latest, Func<int, Task<A350DrawCapture?>> drawNow, Func<int, bool> isDark,
        A350NdInput input, ScreenReaderAnnouncer announcer, Action<int, bool, double> setKnob, Func<int, bool, double?> knob,
        Action? pressAutobrake = null, IA350WindowRows? rows = null, Func<Task<A350LandingExits?>>? aircraftExits = null,
        Func<int, A350DrawCapture?>? pfdLatest = null, Func<int, Task<A350DrawCapture?>>? pfdNow = null, Func<int, string?>? said = null,
        Func<string?>? crash = null, Func<string?>? refused = null, Func<bool>? trackSelected = null,
        Func<Task<A350ArrivalRunways?>>? aircraftRunways = null, Func<bool>? aircraftGone = null, Func<A350NdBeams?>? beams = null)
    {
        _aircraftGone = aircraftGone;
        _beams = beams;
        _aircraftRunways = aircraftRunways;
        _trackSelected = trackSelected;
        _crash = crash;
        _refused = refused;
        _pfdLatest = pfdLatest;
        _pfdNow = pfdNow;
        _said = said;
        _aircraftExits = aircraftExits;
        _pressAutobrake = pressAutobrake;
        _latest = latest;
        _drawNow = drawNow;
        _isDark = isDark;
        _input = input;
        _announcer = announcer;
        _setKnob = setKnob;
        _knob = knob;

        Text = "A350 ND";
        Size = new Size(820, 620);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = true;
        KeyPreview = true;

        _side = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Side" };
        _side.Items.AddRange(new object[] { "Captain", "First officer" });
        _side.SelectedIndex = 0;
        _side.SelectedIndexChanged += (s, e) => { ReadKnobs(); RefreshEfisStates(); _ = RefreshAsync(false); };

        _mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "ND mode" };
        _mode.Items.AddRange(Modes.Cast<object>().ToArray());
        _mode.SelectionChangeCommitted += (s, e) => TurnKnob(true, _mode.SelectedIndex);

        _range = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "ND range" };
        _range.Items.AddRange(Ranges.Cast<object>().ToArray());
        _range.SelectionChangeCommitted += (s, e) => TurnKnob(false, _range.SelectedIndex);

        // The EFIS panel's ND buttons, each its own row and labelled with its light, as the Fenix ND window's buttons.
        if (rows != null)
            _efis = new A350KeyRow(EfisKeys, rows, () => Side, () => _ = AfterActionAsync()) { AccessibleName = "EFIS" };

        // BTV in one step (plan 08, the A380 OANS window's Map and BTV controls): Read exits fills the exit list from the zoomed airport map
        // (never on focus alone: that turned the EFIS knobs, review 2026-11-04); Arm exit reads them again and arms the exit as it stands
        // now; Clear BTV and Arm runway take the aircraft's own steps and put the ND back. The exits' controls come first and the
        // landing runway's after them, in the tab order and on screen (the owner, 2026-12-22: the runway chosen in the MFD is
        // selected already, and arming a runway is only needed to switch to another; from 2026-11-25 until then the runway came
        // first). The Landing runway box holds the arrival airport's runways from the window's opening (FillRunwaysAsync).
        var btv = new FlowLayoutPanel { AutoSize = true, WrapContents = true, AccessibleName = "BTV controls" };
        _readExits = new Button { Text = "Read exits", AutoSize = true, TabIndex = 0 };
        _readExits.Click += async (s, e) => await ReadExitsAsync(Side);
        _exits = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "BTV exit", Width = 200, TabIndex = 1 };
        _armExit = new Button { Text = "Arm exit", AutoSize = true, TabIndex = 2 };
        _armExit.Click += async (s, e) => await ArmExitAsync();
        _runways = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Landing runway", Width = 120, TabIndex = 3 };
        _armRunway = new Button { Text = "Arm runway", AutoSize = true, TabIndex = 4 };
        _armRunway.Click += async (s, e) => await ArmRunwayAsync();
        _clearBtv = new Button { Text = "Clear BTV", AutoSize = true, TabIndex = 5 };
        _clearBtv.Click += async (s, e) => await ClearBtvAsync();
        _btvStatus = new TextBox { ReadOnly = true, AccessibleName = "BTV", Width = 300, TabIndex = 6 };
        btv.Controls.AddRange(new Control[] { _readExits, _exits, _armExit, _runways, _armRunway, _clearBtv, _btvStatus });

        _list = new DisplayListBox
        {
            Dock = DockStyle.Fill, Font = new Font("Consolas", 11), TabIndex = 0, AccessibleName = "ND display",
            AccessibleDescription = "Enter acts on the line; a field takes the box's text. Control plus an arrow drags the map, Alt plus X presses the KCCU's ESC, Backspace its CLR, Page Up and Page Down scroll a list, F5 reads now, Escape closes.",
        };
        _list.SetText("Loading the ND...");

        _scratchpad = new TextBox { AccessibleName = "Text: type, then Enter on a field" };
        _scratchpad.KeyDown += async (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            _list.Focus();
            await ActivateAsync();
        };

        // The Fenix's order: the list first and filling the window, then each control below it in the tab order.
        Controls.Add(_list);
        AddBelowList(_scratchpad);
        AddBelowList(_mode);
        AddBelowList(_range);
        if (_efis != null) AddBelowList(_efis);
        AddBelowList(btv);
        AddBelowList(_side);

        Load += async (s, e) =>
        {
            Activate();
            _list.Focus();
            ReadKnobs();
            await RefreshAsync(false);
            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += async (s2, e2) => await RefreshAsync(false);
            _timer.Start();
            await FillRunwaysAsync();
        };
    }

    private int Side => _side.SelectedIndex < 0 ? 0 : _side.SelectedIndex;

    /// <summary>Shows the window, or brings the open one forward, with focus on the list, as the other display windows do: a second
    /// Alt+N puts the pilot back on the ND's list.</summary>
    public void ShowForm() => _previousWindow = A350WindowOpening.Show(this, _previousWindow, _list);

    /// <summary>The airport the Landing runway box lists, while its runways are the aircraft's own list; null while they were read
    /// off the map the ND showed, or there are none.</summary>
    private string? _runwaysAirport;

    /// <summary>Fills the Landing runway box with the runways of the flight plan's arrival airport as the aircraft itself has
    /// them (<see cref="A350AirportRunways"/>: the ND not touched), the landing runway selected and none where
    /// none is set: as the window opens, and at each Read exits, which is what brings the row up to date after the MFD's
    /// arrival changed (the exits' list is as old as this one). False when it holds none (no arrival airport, its map
    /// not loaded yet): a list of the aircraft's from before is then taken out, as it may be another airport's, and one read
    /// off the map stays.</summary>
    internal async Task<bool> FillRunwaysAsync()
    {
        if (_aircraftRunways == null) return false;
        A350ArrivalRunways? own = null;
        try { own = await _aircraftRunways(); }
        catch (Exception ex)
        {
            // Best-effort: the map's names stay the box's source; each distinct failure once a window, so a report can name it.
            if (_failures.Add("runways: " + ex.Message)) Utils.Logging.Log.Warn("A350Display", "ND window runways: " + ex);
        }
        if (IsDisposed) return false;
        if (own == null)
        {
            if (_runwaysAirport != null) _runways.Items.Clear();
            _runwaysAirport = null;
            return false;
        }
        if (!_runways.Items.Cast<object>().Select(i => i.ToString()).SequenceEqual(own.Runways))
        {
            _runways.Items.Clear();
            foreach (var runway in own.Runways) _runways.Items.Add(runway);
        }
        int landing = own.Landing == null ? -1 : _runways.Items.IndexOf(own.Landing);
        if (_runways.SelectedIndex != landing) _runways.SelectedIndex = landing;
        _runwaysAirport = own.Airport;
        return true;
    }

    private static string EfisSide(int side) => side == 0 ? "LEFT" : "RIGHT";

    /// <summary>The EFIS panel's ND buttons, in its order: the top row's CSTR to ARPT, the bottom row's VOR 1 to VOR 2, then TAXI; the
    /// row each presses on each side. The PFD's LS, VV and baro are the PFD window's (<see cref="A350PfdWindow.Keys"/>).</summary>
    internal static readonly IReadOnlyList<A350WindowKey> EfisKeys = new A350WindowKey[]
    {
        new("CSTR", s => $"A350_EFIS_TSK_1_{EfisSide(s)}"), new("WPT", s => $"A350_EFIS_TSK_2_{EfisSide(s)}"),
        new("VORD", s => $"A350_EFIS_TSK_3_{EfisSide(s)}"), new("NDB", s => $"A350_EFIS_TSK_4_{EfisSide(s)}"),
        new("ARPT", s => $"A350_EFIS_TSK_5_{EfisSide(s)}"),
        new("VOR 1", s => $"A350_EFIS_BSK_1_{EfisSide(s)}"), new("WX", s => $"A350_EFIS_BSK_2_{EfisSide(s)}"),
        new("TERR", s => $"A350_EFIS_BSK_3_{EfisSide(s)}"), new("TRAF", s => $"A350_EFIS_BSK_4_{EfisSide(s)}"),
        new("VOR 2", s => $"A350_EFIS_BSK_5_{EfisSide(s)}"),
        new("TAXI", s => $"A350_EFIS_TAXI_{EfisSide(s)}", Toggle: true),
    };

    /// <summary>A side's ND mode (true) or range knob, the EFIS panel's own row.</summary>
    internal static string KnobRow(int side, bool mode) => $"A350_EFIS_{(mode ? "MODE" : "RANGE")}_{EfisSide(side)}";

    private readonly A350KeyRow? _efis;

    /// <summary>The EFIS buttons, in <see cref="EfisKeys"/>' order; none without the rows to press.</summary>
    internal IReadOnlyList<Button> EfisButtons => _efis?.Buttons ?? (IReadOnlyList<Button>)Array.Empty<Button>();

    /// <summary>The EFIS buttons' labels from their lights on the side shown.</summary>
    internal void RefreshEfisStates() => _efis?.RefreshStates();

    /// <summary>Adds a control below the list, last in the tab order (the Fenix display window's order).</summary>
    private void AddBelowList(Control control)
    {
        control.Dock = DockStyle.Bottom;
        Controls.Add(control);
        control.TabIndex = Controls.Count - 1;
    }

    private void TurnKnob(bool mode, int position)
    {
        if (_settingKnobs || position < 0) return;
        if (_arming)
        {
            _announcer.AnnounceImmediate(StillBusy);
            ReadKnobs();   // the box shows the knob again, not the pick it did not take
            return;
        }
        _setKnob(Side, mode, position);
        _ = AfterActionAsync();
    }

    /// <summary>The boxes follow the knobs (moved in the cockpit too), never while one has the keyboard's list open.</summary>
    private void ReadKnobs()
    {
        _settingKnobs = true;
        try
        {
            if (!_mode.DroppedDown && _knob(Side, true) is double m && (int)m is >= 0 and < 5) _mode.SelectedIndex = (int)m;
            if (!_range.DroppedDown && _knob(Side, false) is double r && (int)r >= 0 && (int)r < Ranges.Count) _range.SelectedIndex = (int)r;
        }
        finally { _settingKnobs = false; }
    }

    /// <summary>Where the pilot stood when the menu or dialog shown came up (<see cref="A350NdPage.OpenedFrom"/>).</summary>
    private A350LinePlace? _openedFrom;

    // How long after a press a message that comes up on the ND is its answer and is said: one press brought SET PLAN MODE, and nothing else
    // told the pilot why no airport came.
    private const int AnswerMs = 6000;
    private long _answersUntil;

    // Page Up or Page Down pressed one of the KCCU's arrows, and the read after it has not come yet.
    private bool _arrowed;

    /// <summary>Set while <see cref="A350NdPage.CloseMenu"/>'s clicks run: the list stands still, so the map's own menu that can come and go
    /// meanwhile is never landed on.</summary>
    private bool _closingMenu;

    internal async Task RefreshAsync(bool now)
    {
        if (IsDisposed || _closingMenu) return;
        if (_busy)
        {
            // A fresh read asked for while one runs follows it fresh, never as a plain read the older draw would then hold back.
            _refreshAgain = true;
            _refreshAgainNow |= now;
            return;
        }
        _busy = true;
        try
        {
            // The side the draw is asked for: a side switched while it is drawn reads its own, never this one's (re-review I1: Enter then
            // clicked the other side's ND at this side's places).
            int drawnFor = Side;
            var fresh = now ? await _drawNow(drawnFor) : null;
            if (IsDisposed) return;
            if (fresh is { Ok: true }) _draws.Took(drawnFor, fresh, _latest(drawnFor));
            int side = Side;
            var cap = _draws.ToShow(side, _latest(side));
            ReadKnobs();
            RefreshEfisStates();
            var before = _lines;
            bool sameSide = _linesSide == side;   // what the other side's ND holds is no news on this one
            int on = _list.SelectedIndex;   // the pilot's own line, before the list changes under it
            (_lines, var shown) = PageLines(cap, _isDark(side), (int?)_knob(side, true), (int?)_knob(side, false), _said?.Invoke(side),
                _crash?.Invoke(), cap == null ? _refused?.Invoke() : null, _trackSelected?.Invoke() == true, _beams?.Invoke());
            _linesSide = side;
            _list.SetLines(shown);
            if (cap != null && BtvStatus(cap, _pfdLatest?.Invoke(side)) is var status && _btvStatus.Text != status) _btvStatus.Text = status;
            // A menu or dialog just opened takes the selection to where a sighted pilot looks, one just closed back to
            // where it was opened, and a tab just opened says itself once, as the MFD's pages do.
            if (A350NdPage.SelectionFor(before, _lines, on, _openedFrom) is int opened && opened < _list.Items.Count)
                _list.SelectedIndex = opened;
            else if (_arrowed && now && A350NdPage.HighlightedOf(_lines) is int boxed && boxed < _list.Items.Count)
                _list.SelectedIndex = boxed;   // an arrow of the KCCU moves the list's own box: the selection goes with it, so each press is heard
            if (now) _arrowed = false;
            _openedFrom = A350NdPage.OpenedFrom(_openedFrom, before, _lines, on);
            if (sameSide && _answersUntil > Environment.TickCount64)
                foreach (string message in A350NdPage.NewMessages(before, _lines)) _announcer.Announce(message);
            if (sameSide && A350NdPage.MapLoaded(before, _lines) is { } airport) _announcer.Announce(airport);
            if ((sameSide || before.Count == 0) && TabOf(_lines) is { } tab && tab != TabOf(before))
            {
                _announcer.Announce(tab);
                int at = _lines.ToList().FindIndex(l => l.Spoken == tab);
                if (at >= 0 && at < _list.Items.Count) _list.SelectedIndex = at;
            }
        }
        catch (Exception ex)
        {
            // Best-effort: the last good page stays; each distinct failure once a window, so a report can name it.
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "ND window refresh: " + ex);
        }
        finally
        {
            _busy = false;
            if (_refreshAgain && !IsDisposed)
            {
                bool again = _refreshAgainNow;
                _refreshAgain = _refreshAgainNow = false;
                _ = RefreshAsync(again);
            }
        }
    }

    /// <summary>The BTV read-out: the exit the ND's BTV block shows (on a zoomed map, its own capture <paramref name="nd"/>) and the
    /// FMA's autobrake word (the side's PFD's own capture <paramref name="pfd"/>, null while it was dark or shown nowhere).</summary>
    internal static string BtvStatus(A350DrawCapture nd, A350DrawCapture? pfd)
    {
        string? brake = Autobrake(pfd);
        string exit = A350BtvArming.ExitShownOf(nd) is { } shown ? $"exit {shown}" : "exit not shown";
        return $"BTV {exit}; autobrake {brake ?? (AutobrakeReadable(pfd) ? "off" : "could not be read")}";
    }

    /// <summary>Whether the side's PFD was read at all, and lit (a dark PFD's own capture draws nothing): without it "no autobrake word"
    /// is not "off".</summary>
    internal static bool AutobrakeReadable(A350DrawCapture? pfd) => pfd is { Ok: true } && !A350UnitSplit.DrewNothing(pfd);

    private const string AutobrakeUnread = "The autobrake could not be read.";

    /// <summary>The FMA's autobrake word, read from the side's PFD's own capture; none while that PFD was dark or shown nowhere.</summary>
    internal static string? Autobrake(A350DrawCapture? pfd) =>
        AutobrakeReadable(pfd) ? A350BtvArming.AutobrakeOf(A350Pfd.Read(pfd!)) : null;

    /// <summary>A fresh read of the side's PFD for BTV's checks; a draw that fails gives the monitor's latest.</summary>
    private async Task<A350DrawCapture?> PfdNowAsync(int side)
    {
        var pfd = _pfdNow != null ? await _pfdNow(side) : null;
        return pfd is { Ok: true } ? pfd : _pfdLatest?.Invoke(side);
    }

    // BTV's sequences work on the side they started on, whatever the side box says meanwhile (re-review M2: a side switched while Clear
    // BTV ran had the rest of its steps click and turn the knobs of the other side's ND): each takes the side once and passes it down.

    /// <summary>Said in place of a press while BTV's steps run (Read exits, Arm exit, Clear BTV, Arm runway).</summary>
    internal const string StillBusy = "The ND is still busy; press it again";

    /// <summary>The KCCU kept for BTV's steps [A350-54], the waits between them too.</summary>
    private IDisposable? _turn;

    /// <summary>Begins BTV's steps, to be ended by <see cref="End"/>: until then no key, line or knob of the window breaks into them
    /// (<see cref="Refused"/>), and with <paramref name="kccu"/> neither does the MFD's or the mailbox's window. False, and said, when
    /// they cannot begin.</summary>
    private bool Begin(bool kccu)
    {
        if (_arming || _input.Busy)
        {
            _announcer.AnnounceImmediate(StillBusy);
            return false;
        }
        if (kccu)
        {
            if (Refused()) return false;
            _turn = _input.Hold();
        }
        _arming = true;
        return true;
    }

    /// <summary>Ends the run, and with it what the run alone may do (<see cref="_finishing"/>: never cleared by a press refused while it
    /// goes, which left BTV armed and the pilot told it was off).</summary>
    private void End()
    {
        _arming = _finishing = false;
        _turn?.Dispose();
        _turn = null;
    }

    /// <summary>Says why the window presses nothing now, BTV's steps running or another window at the KCCU [A350-54]; false when it may
    /// press. A key let through between two steps closed a menu, moved the map or took the focus from the exit's box (review of
    /// PR 392).</summary>
    private bool Refused()
    {
        if ((_arming ? StillBusy : _input.HeldElsewhere) is not { } why) return false;
        _announcer.AnnounceImmediate(why);
        return true;
    }

    /// <summary>Whether another aircraft has taken this one's place: no knob or key is turned in it.</summary>
    private bool Gone => _aircraftGone?.Invoke() == true;

    /// <summary>Whether a run under way ends here [A350-59]: the window closed (Escape does it), which is the pilot's way out of a wait of
    /// a minute, or the aircraft gone. From its last A/BRK press on a run goes to its end, a few seconds, as BTV is then armed or off.</summary>
    private bool Stopped => Gone || IsDisposed && !_finishing;

    private bool _finishing;

    private int KnobNow(int side, bool mode) => _knob(side, mode) is double v ? (int)v : -1;

    /// <summary>A fresh read of <paramref name="side"/>'s ND as lines, with the knobs as they stand; a draw that fails gives the monitor's
    /// latest, unless <paramref name="freshOnly"/> (what is clicked is never found in a draw from before the step, re-review M2).</summary>
    private async Task<(A350DrawCapture? Cap, IReadOnlyList<MfdLine> Lines)> ReadNowAsync(int side, bool freshOnly = false)
    {
        var cap = await _drawNow(side);
        if (cap is not { Ok: true }) cap = freshOnly ? null : _latest(side);
        // With the FCU's TRK/FPA as the list reads it (RefreshAsync), so the window's two reads of one draw give the same lines.
        return (cap, cap == null ? Array.Empty<MfdLine>()
            : A350NdPage.Read(cap, KnobNow(side, true), KnobNow(side, false), _trackSelected?.Invoke() == true, _beams?.Invoke()));
    }

    /// <summary>How long a look that does not wait still tries when its draws fail: a failed draw says nothing of what the ND shows.</summary>
    private const int FailedDrawRetryMs = 1500;

    /// <summary>Waits up to <paramref name="ms"/> for a line the test takes, reading the ND afresh each half second; a line is taken for
    /// gone only from a draw that read, never from one that failed (review m2: with the functions panel open, one failed draw had Clear
    /// BTV click the Functions button, closing it), so a look that does not wait tries again while its draws fail, a moment at most.</summary>
    private async Task<MfdLine?> FindAsync(int side, Func<MfdLine, bool> test, int ms = 4000)
    {
        for (int waited = 0; ; waited += 500)
        {
            if (Stopped) return null;
            var (cap, lines) = await ReadNowAsync(side, freshOnly: true);
            if (lines.FirstOrDefault(test) is { } found) return found;
            if (waited >= (cap == null ? Math.Max(ms, FailedDrawRetryMs) : ms)) return null;
            await Wait(500);
        }
    }

    /// <summary>The landing runway's exits as the aircraft itself has them [A350-23], or null when it holds none.</summary>
    private async Task<A350BtvArming.ExitsRead?> OwnExitsAsync()
    {
        if (_aircraftExits == null) return null;
        try { return A350BtvArming.FromAircraft(await _aircraftExits()); }
        catch (Exception ex)
        {
            // Best-effort: the map's names stay; each distinct failure once a window, so a report can name it.
            if (_failures.Add("exit lines: " + ex.Message)) Utils.Logging.Log.Warn("A350Display", "ND window exit lines: " + ex);
            return null;
        }
    }

    private async Task<bool> ClickAsync(int side, MfdLine line, string? typed = null) =>
        !Stopped && await _input.ActAsync(side, line.ClickX, line.ClickY, typed) == MfdAction.Done;

    /// <summary>Read exits: <see cref="ReadExitsBegunAsync"/> as a step of its own, which presses nothing on the KCCU. Null when the ND
    /// was busy.</summary>
    private async Task<A350BtvArming.ExitsRead?> ReadExitsAsync(int side)
    {
        if (!Begin(kccu: false)) return null;
        try { return await ReadExitsBegunAsync(side, stayZoomed: false); }
        finally { End(); }
    }

    /// <summary>The exits of the landing runway, from the airport map zoomed for the read (said before the knobs move) and the ND put
    /// back unless <paramref name="stayZoomed"/> (Arm exit's own steps put it back): fills the two lists and, unless staying zoomed, says
    /// them. The exits are the aircraft's own exit lines wherever it holds them [A350-23]: then the ND is not moved at all.</summary>
    private async Task<A350BtvArming.ExitsRead> ReadExitsBegunAsync(int side, bool stayZoomed)
    {
        int mode = KnobNow(side, true), range = KnobNow(side, false);
        // The aircraft's own exit lines first [A350-23]: with its airport map loaded and BTV's runway set it holds them,
        // and the ND is not touched. Else the map is put on the ND, which makes the aircraft load the airport, and they are
        // asked for again; only where they cannot be read is the list the map's taxiway names, where they are drawn.
        var own = await OwnExitsAsync();
        bool looked = own == null, move = looked && (mode, range) != (A350BtvArming.PlanMode, A350BtvArming.ZoomRange);
        A350DrawCapture? cap = null;
        IReadOnlyList<MfdLine> lines = Array.Empty<MfdLine>();
        // Stopped after any of the waits below: nothing is filled or said any more, and the ND goes back (Arm exit puts it back itself).
        async Task<A350BtvArming.ExitsRead> StoppedReadAsync()
        {
            if (move && !stayZoomed) await SetEfisAsync(side, mode, range);
            return new A350BtvArming.ExitsRead(null, Array.Empty<A350BtvArming.Exit>());
        }
        if (looked && !Stopped)
        {
            _announcer.AnnounceImmediate(A350BtvArming.ReadingSentence(mode, range));
            if (move) await SetEfisAsync(side, A350BtvArming.PlanMode, A350BtvArming.ZoomRange);
            // The airport's name comes before the exits are placed along the runway (its scale): wait for them a while.
            for (int waited = 0; waited <= 6000 && !Stopped; waited += 500)
            {
                (cap, lines) = await ReadNowAsync(side);
                if ((own = await OwnExitsAsync()) != null || (cap != null && A350BtvArming.ExitsOf(cap).Exits.Count > 0)) break;
                await Wait(500);
            }
            if (!Stopped) own ??= await OwnExitsAsync();
        }
        if (Stopped) return await StoppedReadAsync();
        var read = own ?? (cap == null ? new A350BtvArming.ExitsRead(null, Array.Empty<A350BtvArming.Exit>()) : A350BtvArming.ExitsOf(cap));
        if (own == null && read.Exits.Count == 0 && A350BtvArming.IsMapLoading(lines)) read = read with { MapLoading = true };
        FillExits(read);
        // The Landing runway box: the aircraft's own list of the arrival airport's runways wherever it holds one (asked
        // again here: a look at the map makes the aircraft load the airport), with its landing runway selected. Before
        // (the owner, 2026-12-21) the box took its runways from the map alone, so with the aircraft's own exits read it held
        // the landing runway and nothing to switch to.
        bool ownRunways = await FillRunwaysAsync();
        if (Stopped) return await StoppedReadAsync();
        if (looked)
        {
            var runways = lines.Select(l => System.Text.RegularExpressions.Regex.Match(l.Spoken, @"^Runway (\d{2}[LCR]?)\b")).Where(m => m.Success)
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            if (move && !stayZoomed) await SetEfisAsync(side, mode, range);
            if (Stopped) return read;
            // Only where the aircraft holds no runways is the list the map's names, of the airport the ND showed.
            if (!ownRunways)
            {
                _runways.Items.Clear();
                foreach (var r in runways) _runways.Items.Add(r);
            }
        }
        // The exits' runway is in a list read off the map even when the map was not looked at. The aircraft's own list is the
        // arrival airport's and has its landing runway selected: a runway read off another airport's map is not added to it.
        if (!ownRunways && read.Runway is { } landing)
        {
            if (_runways.Items.IndexOf(landing) < 0) _runways.Items.Add(landing);
            _runways.SelectedIndex = _runways.Items.IndexOf(landing);
        }
        if (!stayZoomed)
            _announcer.Announce(own == null && cap == null ? "The airport map could not be read."
                : A350BtvArming.ExitsSentence(read) + (own == null && read.Exits.Count > 0 ? A350BtvArming.ByTheMapsNames : ""));
        return read;
    }

    /// <summary>Fills the BTV exit box. The exit it held stays selected, found again as Arm exit finds it
    /// (<see cref="A350BtvArming.Recheck"/>: its name, at its distance now); only when it is gone is the first one. Arm exit reads the
    /// exits again too, and with the first one selected after every read a second press after a refusal armed an exit the pilot never
    /// chose (review of PR 392).</summary>
    private void FillExits(A350BtvArming.ExitsRead read)
    {
        var chosen = _exitsRead is { Runway: { } runway } held && _exits.SelectedIndex >= 0 && _exits.SelectedIndex < held.Exits.Count
            ? A350BtvArming.Recheck(held.Exits[_exits.SelectedIndex], runway, read).Exit : null;
        _exitsRead = read;
        _exits.Items.Clear();
        foreach (var e in read.Exits) _exits.Items.Add($"{e.Name}, {e.Metres} m");
        if (_exits.Items.Count > 0) _exits.SelectedIndex = chosen == null ? 0 : read.Exits.ToList().IndexOf(chosen);
    }

    internal async Task ArmRunwayAsync()
    {
        int side = Side;
        if (_runways.SelectedItem is not string rwy)
        {
            if (_arming || _input.Busy) _announcer.AnnounceImmediate(StillBusy);
            else _announcer.Announce(_runways.Items.Count > 0 ? "Choose a landing runway, then Arm runway."
                : "No landing runway is listed yet. With an arrival in the flight plan, press Read exits.");
            return;
        }
        await RunAsync(side, A350BtvArming.RunwaySteps(rwy, KnobNow(side, true), KnobNow(side, false), _runwaysAirport),
            $"Landing runway {rwy} set." + A350BtvArming.Back(KnobNow(side, true), KnobNow(side, false)));
    }

    private async Task ArmExitAsync()
    {
        int side = Side;
        if (_exitsRead?.Runway is not { } runway || _exits.SelectedIndex < 0 || _exits.SelectedIndex >= _exitsRead.Exits.Count)
        {
            if (await ReadExitsAsync(side) is { Exits.Count: > 0 }) _announcer.Announce("Choose an exit, then Arm exit.");
            return;
        }
        var chosen = _exitsRead.Exits[_exits.SelectedIndex];
        int mode = KnobNow(side, true), range = KnobNow(side, false);
        // One run from the exits' read to the ND put back: let go between the two, an action begun meanwhile had the steps refuse
        // themselves as busy, with the ND left on the zoomed Plan (review of PR 392).
        if (!Begin(kccu: true)) return;
        A350BtvArming.Exit? armed;
        try { armed = await ArmBegunAsync(side, chosen, runway, mode, range); }
        finally
        {
            End();
            _ = AfterActionAsync();
        }
        if (armed is not { } exit || Gone) return;
        // Read back what the aircraft shows: BTV on the FMA, and what the ND's exit row showed beside the distance (TOO SHORT),
        // read by the run's last step while the map was still up (the owner, 2026-12-22: "Yes, say it").
        await Wait(1500);
        var after = await PfdNowAsync(side);
        if (Gone) return;
        if (!AutobrakeReadable(after))
        {
            _announcer.AnnounceImmediate(AutobrakeUnread + A350BtvArming.Back(mode, range));
            return;
        }
        string? now = Autobrake(after);
        _announcer.AnnounceImmediate(now == "BTV" ? A350BtvArming.ArmedSentence(exit, mode, range, _exitRowShows)
            : A350BtvArming.NotArmedSentence(exit, now, mode, range, _exitRowShows));
    }

    /// <summary>Arm exit's steps: the exits read again, the exit chosen looked for among them, the autobrake read, then the arming. The
    /// exit as it stands now, or null when a step refused, which is said with the ND put back.</summary>
    private async Task<A350BtvArming.Exit?> ArmBegunAsync(int side, A350BtvArming.Exit chosen, string runway, int mode, int range)
    {
        // Read again first, on the zoom the arming uses: the list may be from another airport or runway (review 2026-11-04).
        var fresh = await ReadExitsBegunAsync(side, stayZoomed: true);
        if (Stopped)
        {
            await StopAsync(side, mode, range);
            return null;
        }
        var (exit, refusal) = A350BtvArming.Recheck(chosen, runway, fresh);
        if (exit == null)
        {
            await SetEfisAsync(side, mode, range);
            _announcer.AnnounceImmediate(refusal + A350BtvArming.Back(mode, range));
            return null;
        }
        var pfd = await PfdNowAsync(side);
        if (Stopped)
        {
            await StopAsync(side, mode, range);
            return null;
        }
        // With the PFD unread the autobrake's state is unknown: not assumed off (A/BRK pressed on a BRK MED would arm the wrong one).
        if (!AutobrakeReadable(pfd))
        {
            await SetEfisAsync(side, mode, range);
            _announcer.AnnounceImmediate(AutobrakeUnread + A350BtvArming.Back(mode, range));
            return null;
        }
        _exitRowShows = null;
        return await StepsAsync(side, A350BtvArming.ArmSteps(runway, exit, mode, range, Autobrake(pfd)), null) ? exit : null;
    }

    /// <summary>Clear BTV, then what the aircraft shows: BTV off the FMA, and whether the exit still stands on the map.</summary>
    private async Task ClearBtvAsync()
    {
        int side = Side;
        var pfd = await PfdNowAsync(side);
        if (Stopped) return;   // nothing has begun: nothing to say
        int mode = KnobNow(side, true), range = KnobNow(side, false);
        if (!AutobrakeReadable(pfd))
        {
            _announcer.AnnounceImmediate(AutobrakeUnread);
            return;
        }
        string? brake = Autobrake(pfd);
        if (!await RunAsync(side, A350BtvArming.ClearSteps(mode, range, brake), null)) return;
        await Wait(1500);
        var after = await PfdNowAsync(side);
        if (Gone) return;
        if (!AutobrakeReadable(after))
        {
            _announcer.AnnounceImmediate(AutobrakeUnread + A350BtvArming.Back(mode, range));
            return;
        }
        string? now = Autobrake(after);
        _announcer.AnnounceImmediate(A350BtvArming.ClearedSentence(now, _exitLeft, brake == "BTV", mode, range));
    }

    /// <summary>Ends a run the window's closing stopped: the ND put back and the pilot told, who hears nothing else of it. With the
    /// aircraft gone nothing is turned or said.</summary>
    private async Task StopAsync(int side, int mode, int range, bool autobrakeOff = false)
    {
        if (mode >= 0) await SetEfisAsync(side, mode, range);
        if (!Gone) _announcer.AnnounceImmediate(A350BtvArming.StoppedSentence(mode, range, autobrakeOff));
    }

    private async Task SetKnobAsync(int side, bool isMode, int target)
    {
        if (Gone || KnobNow(side, isMode) == target)
            return;
        _setKnob(side, isMode, target);
        for (int wait = 0; wait < 12 && !Gone && KnobNow(side, isMode) != target; wait++)
            await Wait(700);
    }

    /// <summary>Turns the side's knobs; on the zoom it waits for the airport map. True when that is still loading
    /// (<see cref="A350BtvArming.MapStillLoadingAsync"/>).</summary>
    private async Task<bool> SetEfisAsync(int side, int mode, int range)
    {
        // One knob at a time, each read back: written together, the range stopped a step short (live 2026-11-03).
        // The aircraft steps a knob in a run of its own (read again until the knob shows the pick): pressed once, then waited for, never
        // pressed again (a repeat of the pick while its run goes is ignored, and one after it would start a second run).
        bool zoom = (mode, range) == (A350BtvArming.PlanMode, A350BtvArming.ZoomRange);
        await SetKnobAsync(side, true, mode);
        if (zoom && Stopped) return false;
        await SetKnobAsync(side, false, range);
        // On the zoom the airport map loads ("ARPT MAP LOADING") before its names are drawn.
        return zoom && await MapStillLoadingAsync(side, A350BtvArming.MapNameMs);
    }

    private Task<bool> MapStillLoadingAsync(int side, int nameMs) => A350BtvArming.MapStillLoadingAsync(async () =>
    {
        var (cap, lines) = await ReadNowAsync(side, freshOnly: true);
        return cap == null ? null : lines;
    }, Wait, () => _announcer.Announce(A350BtvArming.LoadingSentence), nameMs, () => Stopped);

    /// <summary>Runs the steps as one run (<see cref="Begin"/>): <see cref="StepsAsync"/>. False too when it could not begin.</summary>
    private async Task<bool> RunAsync(int side, IReadOnlyList<A350BtvArming.Step> steps, string? done)
    {
        if (!Begin(kccu: true)) return false;
        try { return await StepsAsync(side, steps, done); }
        finally
        {
            End();
            _ = AfterActionAsync();
        }
    }

    /// <summary>Runs the steps against fresh reads, saying a step that fails and putting the ND back even then; says
    /// <paramref name="done"/> at the end when given. False when a step failed or the run was <see cref="Stopped"/>.</summary>
    private async Task<bool> StepsAsync(int side, IReadOnlyList<A350BtvArming.Step> steps, string? done)
    {
        var back = steps.OfType<A350BtvArming.SetEfis>().Skip(1).FirstOrDefault();
        // On the zoomed Plan already, no step of its own waits for the map.
        if (back == null && await MapStillLoadingAsync(side, 0))
        {
            _announcer.AnnounceImmediate(A350BtvArming.StillLoadingSentence);
            return false;
        }
        int lastBrake = steps.ToList().FindLastIndex(s => s is A350BtvArming.PressAutobrake);
        bool brakeOff = false;   // A/BRK went off for the exit and is not on again [A350-51]
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (i == lastBrake && !Stopped) _finishing = true;
            // Whether the step is taken is settled before it: the window closed in the press's own wait takes back no press.
            bool taken = !Stopped;
            string? failed = taken ? await DoAsync(side, step) : null;
            if (step is A350BtvArming.PressAutobrake && taken && failed == null) brakeOff = i < lastBrake;
            if (Stopped)
            {
                await StopAsync(side, back?.Mode ?? -1, back?.Range ?? -1, brakeOff);
                return false;
            }
            if (failed != null)
            {
                if (back != null) await SetEfisAsync(side, back.Mode, back.Range);
                _announcer.AnnounceImmediate(failed + A350BtvArming.Back(back?.Mode ?? -1, back?.Range ?? -1));
                return false;
            }
            await Wait(600);
        }
        if (done != null) _announcer.AnnounceImmediate(done);
        return true;
    }

    /// <summary>One step, as the pilot's clicks take it; the reason it could not be taken, or null.</summary>
    private async Task<string?> DoAsync(int side, A350BtvArming.Step step)
    {
        switch (step)
        {
            case A350BtvArming.SetEfis s:
                return await SetEfisAsync(side, s.Mode, s.Range) ? A350BtvArming.StillLoadingSentence : null;
            case A350BtvArming.SetLandingRunway r:
                // The LANDING tab holds the runway already (the FMS arrival's): the map is never clicked. At KJFK (2026-11-21) 13L's name
                // shares its point with taxiways C1 and U1, and a click there opened their menu, which has no SET LDG RWY.
                if (await LandingTabHoldsAsync(side, r.Runway)) return null;
                // A runway listed for an airport (the aircraft's own list, the flight plan's arrival) is clicked on that airport's map
                // alone: on the ground the ND in Plan shows the departure's, where a runway of the same name would be set instead.
                if (r.Airport is { } listed && await FindAsync(side, l => A350BtvArming.IsAirportLine(l.Spoken), 2000) is { } shown
                    && !A350BtvArming.MapShows(shown.Spoken, listed))
                    return A350BtvArming.OtherAirportSentence(r.Runway, listed);
                // A click with a menu open only closes it (live 2026-10-30): a menu left open would take the runway's click.
                await CloseMenuAsync(side);
                var ident = await FindAsync(side, l => l.Kind == "map" && System.Text.RegularExpressions.Regex.IsMatch(l.Spoken, $@"^Runway {System.Text.RegularExpressions.Regex.Escape(r.Runway)}[ ,]"));
                if (ident == null) return $"Runway {r.Runway} is not on the airport map.";
                if (!await ClickAsync(side, ident)) return "The ND cannot be reached.";
                var set = await FindAsync(side, l => l.Kind == "menu" && l.Spoken.StartsWith("SET ", StringComparison.Ordinal), 3000);
                if (set == null || !set.Spoken.StartsWith("SET LDG RWY", StringComparison.Ordinal) || set.Spoken.EndsWith(", grey", StringComparison.Ordinal))
                {
                    await CloseMenuAsync(side);
                    return set != null && !set.Spoken.StartsWith("SET LDG RWY", StringComparison.Ordinal)
                        ? A350BtvArming.HiddenRunwaySentence(r.Runway)
                        : "SET LDG RWY is not available: is the airport in the flight plan?";
                }
                return await ClickAsync(side, set) ? null : "The ND cannot be reached.";
            case A350BtvArming.OpenLandingTab:
                if (await FindAsync(side, l => l.Kind == "tab" && l.Spoken.StartsWith("LANDING tab", StringComparison.Ordinal), 0) == null
                    && await FindAsync(side, l => l.Spoken == "Functions button", 2000) is { } functions)
                    await ClickAsync(side, functions);
                var tab = await FindAsync(side, l => l.Kind == "tab" && l.Spoken.StartsWith("LANDING tab", StringComparison.Ordinal), 3000);
                if (tab == null) return "The map's LANDING tab did not open.";
                return tab.Spoken.EndsWith(", selected", StringComparison.Ordinal) || await ClickAsync(side, tab) ? null : "The ND cannot be reached.";
            case A350BtvArming.TypeExit t:
                // The field is read for the distance before the next step presses A/BRK [A350-52]: keys that went to the MFD leave it
                // as it stood (KMIA, 2026-12-21: the MFD answered ENTRY OUT OF RANGE, and A/BRK then armed BRK MED). The entry's ESC
                // lets go whatever held the KCCU's keys, so it is typed once more before the window gives up.
                for (int attempt = 1; ; attempt++)
                {
                    var field = await FindAsync(side, A350BtvArming.IsExitField, 3000);
                    if (field == null || field.Spoken.EndsWith(", grey", StringComparison.Ordinal))
                        return A350BtvArming.EntryRefusal(t, "BTV EXIT AT is not available: set the landing runway first.");
                    if (!await ClickAsync(side, field, t.Metres.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                        return A350BtvArming.EntryRefusal(t, "The ND cannot be reached.");
                    var entry = await A350BtvArming.EntryWithinAsync(field.Spoken,
                        async () => (await FindAsync(side, A350BtvArming.IsExitField, 0))?.Spoken, t.Metres, Wait);
                    if (entry != A350BtvArming.ExitEntry.NotTaken) return null;
                    Utils.Logging.Log.Info("A350Display", FormattableString.Invariant($"ND {side + 1}: BTV EXIT AT did not take {t.Metres}, try {attempt}"));
                    if (attempt == 2) return A350BtvArming.ExitNotTakenSentence(t);
                }
            case A350BtvArming.ClearExit:
                var box = await FindAsync(side, A350BtvArming.IsExitField, 3000);
                if (box == null) return "BTV EXIT AT is not on the map's LANDING tab.";
                if (!await ClickAsync(side, box)) return "The ND cannot be reached.";
                bool cleared = await _input.PressInTurnAsync(side, new[] { "CLR", "ENTER" });
                if (Gone) return null;
                await _input.ReleaseEntryAsync(side);   // the box keeps the focus after ENTER, as after an entry [A350-18]
                if (!cleared) return A350MfdInput.KeysNotTakenSaid;
                _exitLeft = null;
                for (int waited = 0; waited <= A350BtvArming.EntryShownMs && !Gone; waited += A350BtvArming.ReadEveryMs)
                {
                    _exitLeft = (await FindAsync(side, A350BtvArming.IsExitField, 0))?.Spoken ?? _exitLeft;   // (a reading without the box takes nothing back)
                    if (_exitLeft != null && !A350BtvArming.HoldsExit(_exitLeft)) break;
                    await Wait(A350BtvArming.ReadEveryMs);
                }
                return null;
            case A350BtvArming.CloseFunctions:
                if (await FindAsync(side, l => l.Kind == "tab", 0) != null && await FindAsync(side, l => l.Spoken == "Functions button", 1000) is { } open)
                    await ClickAsync(side, open);
                // A map menu left open (the panel's clicks leave it, live 2026-11-21) is closed once the panel is.
                await CloseMenuAsync(side);
                return null;
            case A350BtvArming.PressAutobrake p:
                if (_pressAutobrake == null) return "The A/BRK pushbutton cannot be reached from here.";
                for (int i = 0; i < p.Times && !Gone; i++)
                {
                    _pressAutobrake();
                    await Wait(1500);
                }
                return null;
            case A350BtvArming.ReadExitRow:
                // The row is waited for a moment (a draw that fails says nothing of it); with none drawn nothing is added.
                _exitRowShows = await FindAsync(side, l => A350BtvArming.IsExitRow(l.Spoken), A350BtvArming.ExitRowDrawMs) is { } exitRow
                    ? A350BtvArming.ExitRowRemark(exitRow.Spoken) : null;
                return null;
        }
        return null;
    }

    /// <summary>True when the function panel's LANDING tab already holds <paramref name="runway"/> with BTV EXIT AT open (left open on it,
    /// for the next step); else the panel is closed again, for the map's click. The tab is read until it holds the runway, a moment at
    /// most: just clicked, it is not drawn in the next read [A350-52].</summary>
    private async Task<bool> LandingTabHoldsAsync(int side, string runway)
    {
        if (await DoAsync(side, new A350BtvArming.OpenLandingTab()) == null
            && await A350BtvArming.LandingTabHoldsWithinAsync(async () => (await ReadNowAsync(side, freshOnly: true)).Lines, runway, Wait))
            return true;
        await DoAsync(side, new A350BtvArming.CloseFunctions());
        return false;
    }

    internal const string MenuStillOpen = "The menu is still open";

    /// <summary>How many clicks a menu is given to go: a point's menu takes two on the airport map [A350-64].</summary>
    private const int CloseMenuClicks = 4;

    /// <summary>Closes a menu open on the map with a click beside it (<see cref="A350NdPage.PointsBesideMenu"/>), read afresh after each
    /// and clicked again, at another point, while one is shown [A350-64]. Null once none is; else why not.</summary>
    private async Task<string?> CloseMenuAsync(int side)
    {
        var clicked = new HashSet<(float X, float Y)>();
        while (await FindAsync(side, l => l.Kind == "menu", 0) != null)
        {
            var (cap, lines) = await ReadNowAsync(side, freshOnly: true);
            if (cap == null || !A350NdPage.MenuOnMap(lines)) return null;
            var free = A350NdPage.PointsBesideMenu(cap).Where(p => !clicked.Contains(p)).Take(1).ToList();
            if (clicked.Count == CloseMenuClicks || free.Count == 0) return MenuStillOpen;
            clicked.Add(free[0]);
            if (!await ClickAsync(side, new MfdLine("map", "", free[0].X, free[0].Y))) return _input.Said ?? CannotBeReached;
            await Wait(600);
        }
        return null;
    }

    /// <summary>The <see cref="A350NdPage.CloseMenu"/> row: leaves a menu without choosing, as the sighted pilot's click elsewhere does.</summary>
    private async Task CloseMenuPressedAsync()
    {
        if (!Begin(kccu: true)) return;
        string? why;
        try
        {
            _closingMenu = true;
            why = await CloseMenuAsync(Side);
        }
        finally
        {
            _closingMenu = false;
            End();
        }
        if (Gone || IsDisposed) return;
        if (why != null) _announcer.AnnounceImmediate(why);
        await RefreshAsync(true);
    }

    internal const string NoAirportMapHere = "Blank: the airport map is not drawn on this screen. The map is, from 10 NM.";

    private static string? TabOf(IReadOnlyList<MfdLine> lines) =>
        lines.FirstOrDefault(l => l.Kind == "tab" && l.Spoken.EndsWith(", selected", StringComparison.Ordinal))?.Spoken;

    /// <summary>The ND's lines (from its own capture) and what the list shows: a dark screen shows dark, with nothing to click, and with
    /// no capture (none yet, or none young enough) there is nothing to click either. <paramref name="said"/>, where the ND is when not at
    /// home ("On the {unit} screen."), is the first line; with nothing drawn it says why (its unit starting, no unit showing it).
    /// <paramref name="crash"/>, the aircraft's crash window's sentence while it shows, comes before all of it ([A350-35]). With no capture
    /// and nothing said, <paramref name="refused"/>, the display reader's refusal while it refuses the A350, stands in place of "not
    /// available yet" (final review I1). <paramref name="trackSelected"/>: the FCU in TRK/FPA, the selected mark read "Selected track";
    /// <paramref name="beams"/>: where the bars and bearing pointers stand.</summary>
    internal static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<string> Shown) PageLines(A350DrawCapture? cap, bool dark,
        int? mode = null, int? range = null, string? said = null, string? crash = null, string? refused = null, bool trackSelected = false,
        A350NdBeams? beams = null)
    {
        // Nothing to click: the sentence heads what the list shows alone.
        if (dark)
            return (Array.Empty<MfdLine>(), A350DisplayRows.Headed(crash, new[] { Aircraft.IniBuildsA350Definition.DarkScreen }));
        if (cap == null)
            return (Array.Empty<MfdLine>(), A350DisplayRows.Headed(crash, new[] { said ?? refused ?? Aircraft.IniBuildsA350Definition.NotAvailableYet }));
        var lines = A350NdPage.WithClose(A350NdPage.Read(cap, mode, range, trackSelected, beams));
        if (lines.All(l => l.Spoken == A350NdPage.AircraftSymbol)) lines = Array.Empty<MfdLine>();   // where a click would land, on a screen that draws nothing
        // Away from home the aircraft draws no airport map: at a zoom range the ND's half stays black (captain's outer screen, OTHH 2026-12-25).
        if (said != null && lines.Count == 0 && range is null or < A350NdPage.FirstRangePosition) lines = new[] { new MfdLine("text", NoAirportMapHere, -1, -1) };
        if (said != null) lines = new[] { new MfdLine("text", said, -1, -1) }.Concat(lines).ToList();
        return A350DisplayRows.Headed(crash, lines, lines.Count == 0 ? new[] { "The ND shows nothing." } : lines.Select(l => l.Spoken).ToList());
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    /// <summary>Every wait the window takes: between a press and its fresh read, and between BTV's steps and reads (tests replace it).</summary>
    internal Func<int, Task> Wait { get; set; } = Task.Delay;

    /// <summary>After a press: a fresh read once the aircraft has taken it; a later press within the wait takes this one's place, so
    /// presses close together read one draw, after the last, as the display windows do (re-review M10).</summary>
    internal async Task AfterActionAsync()
    {
        int generation = ++_actionGeneration;
        await Wait(600);
        if (IsDisposed || generation != _actionGeneration) return;
        await RefreshAsync(true);
    }

    private async Task ActivateAsync()
    {
        if (Refused()) return;
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _lines.Count) return;
        if (_linesSide != Side)
        {
            _announcer.AnnounceImmediate("The list was the other side's ND; reading this side's now");
            await RefreshAsync(false);
            return;
        }
        var line = _lines[i];
        if (line.Kind == A350NdPage.CloseKind)
        {
            await CloseMenuPressedAsync();
            return;
        }
        if (line.ClickX < 0)
        {
            _announcer.AnnounceImmediate("Nothing to press on this line");
            return;
        }
        string typed = _scratchpad.Text.Trim();
        if (A350MfdWindow.EmptyEntryRefusal(line, typed) is { } typeFirst)
        {
            _announcer.AnnounceImmediate(typeFirst);   // a field clicked with nothing to type would only be left in focus [A350-18]
            return;
        }
        bool types = line.Kind == "field" && typed.Length > 0;
        bool overMenu = line.Kind == "map" && A350NdPage.MenuOnMap(_lines);
        var done = await _input.ActAsync(Side, line.ClickX, line.ClickY, types ? typed : null);
        if (Gone) return;
        switch (done)
        {
            case MfdAction.Busy:
                return;
            case MfdAction.Unreachable or MfdAction.HeldElsewhere:
                AnnounceUnreachable();
                return;
            case MfdAction.NoKey:
                _announcer.AnnounceImmediate("The KCCU has no key for a character in " + typed);
                return;
        }
        if (types)
        {
            _scratchpad.Clear();
            _announcer.Announce(A350BtvArming.MfdOnFlightPlan.Trim());   // the KCCU typing put the side's MFD on its F-PLN (A350NdInput)
        }
        int mine = _actionGeneration + 1;
        _answersUntil = Environment.TickCount64 + AnswerMs;
        await AfterActionAsync();
        if (types) await SayNotTakenAsync(line, typed);
        if (line.Kind != "map") return;
        // With a menu open, the aircraft may only close it on a click elsewhere: Enter on a name asks for that name's menu.
        if (overMenu && NoMenuCame(mine))
        {
            if (await _input.ActAsync(Side, line.ClickX, line.ClickY, null) != MfdAction.Done || !NoMenuCame(mine)) return;
            mine = _actionGeneration + 1;
            await AfterActionAsync();
        }
        // A name of the map with no menu of its own (a navaid, a waypoint off the plan) else answers Enter with silence. Read twice: the
        // aircraft may draw the menu after the first read.
        if (!NoMenuCame(mine)) return;
        await Wait(900);
        await RefreshAsync(true);
        if (NoMenuCame(mine)) _announcer.Announce(NoMenuThere);
    }

    /// <summary>After a typed entry, a box that still reads as before without holding what was typed (0 for BTV EXIT AT, 2026-12-25): the
    /// ND has no line for a refusal. "No change" is true too of a name for what the box holds already (CMB, with VCBI in it).</summary>
    private async Task SayNotTakenAsync(MfdLine field, string typed)
    {
        int mine = _actionGeneration;
        for (int read = 0; ; read++)
        {
            if (IsDisposed || Gone || mine != _actionGeneration) return;
            var now = _lines.FirstOrDefault(l => l.Kind == "field" && l.ClickX == field.ClickX && l.ClickY == field.ClickY);
            if (now?.Spoken != field.Spoken || field.Spoken.Split(new[] { ' ', ',', ':' }).Contains(typed, StringComparer.OrdinalIgnoreCase)) return;
            if (read == 3) break;
            await Wait(600);
            await RefreshAsync(true);
        }
        _announcer.Announce("No change, " + A350MfdWording.Speak("field", field.Spoken));
    }

    // After a press on the map, the last one of the window: no menu is on it.
    private bool NoMenuCame(int press) => !IsDisposed && !Gone && press == _actionGeneration && !A350NdPage.MenuOnMap(_lines);

    /// <summary>What Enter on a name of the map says when no menu came.</summary>
    internal const string NoMenuThere = "No menu there";

    private async Task DragAsync(float dx, float dy)
    {
        if (Refused()) return;
        var done = await _input.DragAsync(Side, DragFromX, DragFromY, DragFromX + dx, DragFromY + dy);
        if (Gone) return;
        if (done is MfdAction.Unreachable or MfdAction.HeldElsewhere)
        {
            AnnounceUnreachable();
            return;
        }
        await AfterActionAsync();
    }

    /// <summary>An action the ND took nothing of: why the input says (a dark, starting or not-shown ND, <see cref="A350NdInput.Said"/>),
    /// else that the Coherent debugger may not be running.</summary>
    internal const string CannotBeReached = "The ND cannot be reached: is the Coherent debugger running?";

    private void AnnounceUnreachable() => _announcer.AnnounceImmediate(_input.Said ?? CannotBeReached);

    private void PressKey(string key)
    {
        if (Refused() || _input.Busy) return;
        _input.Press(Side, key);
        _arrowed = key is "UP" or "DOWN";
        _ = AfterActionAsync();
    }

    /// <summary>The map drag a key asks for: Ctrl+arrows on the ND list only, as the MFD window's (review 2026-11-04: from the text box they
    /// dragged the map instead of moving by word). The view moves the way the arrow says, so the map is dragged the other way.</summary>
    internal static (float Dx, float Dy)? DragFor(Keys keyData, bool onList) => !onList ? null : keyData switch
    {
        Keys.Control | Keys.Up => (0, DragPixels),
        Keys.Control | Keys.Down => (0, -DragPixels),
        Keys.Control | Keys.Left => (DragPixels, 0),
        Keys.Control | Keys.Right => (-DragPixels, 0),
        _ => null,
    };

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (DragFor(keyData, ActiveControl == _list) is var (dx, dy))
        {
            _ = DragAsync(dx, dy);
            return true;
        }
        switch (keyData)
        {
            case Keys.Alt | Keys.X: PressKey("ESC"); return true;
            // F5 once a press: a held key repeats, and each repeat would queue a full reading (re-review M11).
            case Keys.F5:
                if (A350DisplayWindow.FirstPress(msg.LParam)) _ = RefreshAsync(true);
                return true;
            // Escape closes, unless it is closing a combo's open list (ND mode, range, the BTV lists): the base display window's rule.
            case Keys.Escape when A350DisplayWindow.EscapeCloses(ActiveControl is ComboBox { DroppedDown: true }): Close(); return true;
        }
        if (ActiveControl == _list)
        {
            switch (keyData)
            {
                case Keys.Enter: _ = ActivateAsync(); return true;
                case Keys.Back: PressKey("CLR"); return true;
                // An option list's own scrollbar takes no mouse: the KCCU's arrows move through it (live: LDG PERF CODE's 6 in 4 rows).
                case Keys.PageUp: PressKey("UP"); return true;
                case Keys.PageDown: PressKey("DOWN"); return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        // The window the pilot came from comes back as this one closes, as in the other display windows (re-review M12).
        if (!e.Cancel && _previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer?.Stop();
        _timer?.Dispose();
        _timer = null;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer?.Stop();
            _timer?.Dispose();
            _timer = null;
        }
        base.Dispose(disposing);
    }
}
