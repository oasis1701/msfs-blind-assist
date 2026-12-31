using System.ComponentModel;
using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Aircraft.G1000.Window;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.G1000;

/// <summary>
/// The G1000 PFD or MFD as a window on the A350 and A380 MFD windows' model: one list of lines, each saying what it is
/// (<see cref="G1000Screen.Shown(G1000Line)"/>), a scratchpad, and Enter on the line the pilot is on (<see cref="G1000Keys"/>). The
/// G1000's own cursor is never the pilot's business: the agent moves it to the line, checks it is there and presses, all in one call
/// (A.winAct). A window, list or question open over the page is all the page list then shows. Used by every aircraft on the stock
/// G1000 (<see cref="IG1000DisplayOwner"/>).
///
/// Two readings of one display: the old rows (<see cref="CoherentDisplayClient.RowsUpdated"/>) feed the aircraft, which announces its
/// cautions and modes from them, and tell the window that something changed; the lines come from A.winRead.
/// </summary>
public sealed partial class G1000Window : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const string ReadCall = "window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.winRead()";
    private const string PagesCall = "window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.pageList()";

    /// <summary>The bezel's buttons, each with its Alt letter where it has one.</summary>
    private static readonly (string Text, string Key, Keys Hotkey)[] Bezel =
    {
        ("&Flight plan", "FPL_Push", Keys.Alt | Keys.F), ("&Direct-To", "DIRECTTO", Keys.Alt | Keys.D),
        ("&Procedures", "PROC_Push", Keys.Alt | Keys.P), ("&Menu", "MENU_Push", Keys.Alt | Keys.M),
        ("Clear", "CLR", Keys.None), ("Range in", "RANGE_DEC", Keys.Control | Keys.PageDown), ("Range out", "RANGE_INC", Keys.Control | Keys.PageUp),
    };

    private readonly CoherentDisplayClient _client;
    private readonly SimConnectManager _sim;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly IG1000DisplayOwner? _owner;
    private readonly string _title, _side;

    private readonly ComboBox _goTo;
    private readonly DisplayListBox _list, _softkeys, _extra;
    private readonly TextBox _scratchpad;
    /// <summary>The list Enter in the scratchpad acts on: the page's, or the radios' once the pilot was last there.</summary>
    private DisplayListBox _acting;

    private readonly System.Windows.Forms.Timer _connectWatchdog = new() { Interval = 6000 };
    private readonly System.Windows.Forms.Timer _holdTimer = new() { Interval = 400 };
    private readonly System.Windows.Forms.Timer _goToTimer = new() { Interval = 100 };
    private readonly System.Windows.Forms.Timer _mapTimer = new() { Interval = 3000 };
    private readonly A350SettledChoice _goToChoice = new(TimeSpan.FromMilliseconds(350));

    /// <summary>What the lists show; null before the first read.</summary>
    private G1000Screen? _screen;
    private readonly G1000Place _place = new(), _extraPlace = new();
    private List<(string Key, string Name, string Label)> _pages = new();
    private IntPtr _previousWindow;
    private bool _gotRows, _disposed, _reading, _readAgain, _readFailureLogged;

    /// <summary>Runs one expression on the display and gives its answer, "" when there is none. Tests replace it, and the rest below.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, Task<string>> Invoke { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<int, Task> Wait { get; set; } = Task.Delay;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
    /// <summary>Whether Shift is down, which a typed character does not say.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<bool> ShiftDown { get; set; } = () => ModifierKeys.HasFlag(Keys.Shift);
    /// <summary>Whether the pilot is on the page list, with this window in front.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<bool> ListFocused { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<bool> Connected { get; set; }
    /// <summary>Sends calculator code that must never be dropped as a repeat (DA40G-2).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> Calculate { get; set; }

    internal ComboBox GoTo => _goTo;
    internal DisplayListBox PageList => _list;
    internal DisplayListBox SoftkeyList => _softkeys;
    internal DisplayListBox ExtraList => _extra;
    internal TextBox Scratchpad => _scratchpad;

    public G1000Window(string title, string viewNeedle, string side, SimConnectManager sim, ScreenReaderAnnouncer announcer,
        IG1000DisplayOwner? owner = null)
    {
        (_title, _side, _sim, _announcer, _owner) = (title, side, sim, announcer, owner);
        _previousWindow = GetForegroundWindow();

        Text = title;
        Size = new Size(820, 620);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _goTo = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Go to page", TabIndex = 0 };
        _goTo.SelectionChangeCommitted += (_, _) => { _goToChoice.Changed(_goTo.SelectedIndex, Now()); _goToTimer.Start(); };
        _goToTimer.Tick += (_, _) => GoToTick();

        // SuppressTypeAhead: plus and minus are keys of the list, and a letter must not move the pilot off their line.
        _list = NewList(1, side == "PFD" ? "Display" : "Page", DockStyle.Fill, 0);
        _list.SuppressTypeAhead = true;
        _list.AccessibleDescription = "Enter acts on the line; an edit line takes the scratchpad. Delete removes a waypoint or empties a box. "
            + "Plus and Minus step a spin button. Backspace goes back. "
            + (side == "PFD" ? "" : "Space highlights a waypoint and reads its weather. Page Up and Page Down change the page. ")
            + "Alt plus S is the scratchpad, Alt plus K the softkeys, F5 refreshes.";
        _scratchpad = new TextBox
        {
            Dock = DockStyle.Bottom, TabIndex = 2, AccessibleName = "Scratchpad: type, then Enter on a line",
            AccessibleDescription = "Enter sends it to the selected line. Escape clears it.",
        };
        _softkeys = NewList(3, "Softkeys", DockStyle.Bottom, 130);
        _extra = NewList(4, "Radios and gauges", DockStyle.Bottom, 110);
        _acting = _list;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 5, WrapContents = true };
        foreach (var (text, key, hotkey) in Bezel)
        {
            var button = new Button { Text = text, AutoSize = true, TabIndex = buttons.Controls.Count };
            button.Click += (_, _) => PressBezel(key, null);
            buttons.Controls.Add(button);
        }

        foreach (var list in new[] { _list, _extra })
        {
            list.KeyPress += (_, e) =>
            {
                // The two keys side by side, never with Shift (the owner's ruling, 2026-12-30): '=' is the plus key as it is
                // pressed on a US keyboard, '+' the number pad's, or the main one where that needs no Shift.
                if (e.KeyChar is not ('+' or '=' or '-') || ShiftDown()) return;
                e.Handled = true;
                _acting = list;
                if (SelectedLine(list) is { } line) _ = RunAsync(G1000Keys.Step(line, e.KeyChar != '-'), line);
                else Say(NothingThere);
            };
            list.Enter += (_, _) => _acting = list;
        }

        // Docked bottom-up: the last added of the bottom ones is the highest.
        Controls.Add(_list);
        Controls.Add(_scratchpad);
        Controls.Add(_softkeys);
        Controls.Add(_extra);
        Controls.Add(buttons);
        Controls.Add(_goTo);
        ActiveControl = _list;
        _list.SetText("Connecting to the display...");

        _client = new CoherentDisplayClient(viewNeedle, pollIntervalMs: 1200, agentFileName: "coherent-da40-g1000-agent.js");
        _client.RowsUpdated += OnRowsUpdated;
        // A client error must reach the pilot: "Connecting to the display..." for ever is a hung app to them.
        _client.Error += OnClientError;
        Invoke = _client.InvokeAsync;
        Connected = () => _sim.IsConnected;
        ListFocused = () => _list.Focused;
        Calculate = _sim.ExecuteCalculatorCodeUnique;

        _connectWatchdog.Tick += (_, _) =>
        {
            _connectWatchdog.Stop();
            if (_disposed || _gotRows) return;
            _list.SetLines(new List<string>
            {
                "Could not read the display.",
                "The G1000 allows only one debugger connection per screen, so the usual",
                "cause is that something else is already reading this one, such as another",
                "copy of this window or a developer tool.",
                "Check the sim is running with the aircraft loaded, then press F5."
            });
        };
        _holdTimer.Tick += (_, _) => HoldTick();
        _mapTimer.Tick += (_, _) => { if (ContainsFocus) MapTick(); };

        Load += (_, _) =>
        {
            // ONE INSPECTOR SOCKET PER VIEW: the background CAS watcher lets go of the PFD before the window reads it, and
            // rides the window's connection until it closes.
            if (_side == "PFD") _owner?.SuspendCasMonitor(true, _client.InvokeAsync);
            _client.Start();
            _connectWatchdog.Start();
            if (_side != "PFD") _mapTimer.Start();
        };
        FormClosed += (_, _) =>
        {
            _disposed = true;
            StopTimers();
            _client.RowsUpdated -= OnRowsUpdated;
            _client.Error -= OnClientError;
            _client.Stop();
            _client.Dispose();
            if (_side == "PFD") _owner?.SuspendCasMonitor(false);
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    private static DisplayListBox NewList(int tab, string name, DockStyle dock, int height)
    {
        var list = new DisplayListBox { Dock = dock, TabIndex = tab, AccessibleName = name, SelectFirstOnPopulate = true, Font = new Font("Consolas", 11) };
        if (height > 0) list.Height = height;
        return list;
    }

    /// <summary>Opens the window, or brings the open one to the front, with focus on the page list.</summary>
    /// <param name="page">The page to open it on, by its name in the page list; "" for the page that is up.</param>
    public void ShowForm(string page = "")
    {
        IntPtr foreground = GetForegroundWindow();
        if (!IsHandleCreated || foreground != Handle) _previousWindow = foreground;
        Show();
        BringToFront();
        Activate();
        TopMost = true;   // the key opens it while the sim has the foreground
        TopMost = false;
        MoveFocus(_list);
        OpenOn(page);
    }

    /// <summary>The page a key asked for, by its name in the page list, while the window has yet to read the display.</summary>
    private string _wanted = "";

    /// <summary>Goes to the page a key asked for, in a window that is already up. One still connecting does it on its first read
    /// (<see cref="OpenedOnAsync"/>), and a display that is off or starting up has no page to go to.</summary>
    internal void OpenOn(string page)
    {
        _wanted = "";
        if (page.Length == 0 || _screen is { Dark: true } or { Startup: true }) return;
        if (_screen == null || _pages.Count == 0) { _wanted = page; return; }
        string key = PageKey(page);
        if (key.Length > 0 && key == _screen.Page && !_screen.Over) return;
        if (key.Length > 0) _ = GoToAsync(key);
        else Say(PageDidNotOpen);
    }

    /// <summary>The read a window opens with, on the page a key asked for: the display is taken there before anything is shown, so
    /// the page that was up is neither said nor read.</summary>
    private async Task<G1000Screen> OpenedOnAsync(G1000Screen now)
    {
        string wanted = _wanted;
        _wanted = "";
        if (now.Dark || now.Startup) return now;
        await LoadPagesAsync(now);
        string key = PageKey(wanted);
        if (_disposed || key.Length > 0 && key == now.Page && !now.Over) return now;
        if (key.Length == 0 || await Invoke(GoPageCall(key)) != "ok") { if (!_disposed) Say(PageDidNotOpen); return now; }
        return (await ReadUntilAsync(s => s.Page == key && !s.Over)).Now ?? now;
    }

    private string PageKey(string name) => _pages.FirstOrDefault(p => p.Name == name).Key ?? "";

    private void MoveFocus(Control control)
    {
        ActiveControl = control;
        control.Focus();
    }

    private void OnClientError(string message)
    {
        if (_disposed) return;
        _screen = null;   // Enter must not act on a line that is no longer listed
        _list.SetLines(new List<string> { "Display error: " + message, "Press F5 to retry." });
    }

    // ------------------------------------------------------------------ reading

    /// <summary>The display drew something new. The aircraft hears it FIRST and always: the PFD window holds the CAS watcher's
    /// connection, so this is what keeps the cautions speaking. On the UI thread, where the client was made.</summary>
    internal void OnRowsUpdated(List<string> rows)
    {
        if (_disposed) return;
        _gotRows = true;
        if (_side == "PFD") _owner?.ProcessCasRows(rows);
        else _owner?.NoteDisplayUnits(rows);
        _ = RefreshAsync(false);
    }

    private async Task<G1000Screen?> ReadAsync()
    {
        string raw = await Invoke(ReadCall);
        var screen = G1000Screen.Parse(raw);
        if (screen == null && raw.Length > 0 && !_readFailureLogged)
        {
            _readFailureLogged = true;
            Log.Warn("G1000", "winRead: " + raw[..Math.Min(raw.Length, 300)]);
        }
        return screen;
    }

    /// <summary>Reads the display and shows it. <paramref name="asked"/>: the pilot pressed F5, so nothing is held back and no answer
    /// is said. A press that is running reads for itself.</summary>
    private async Task RefreshAsync(bool asked)
    {
        if (Busy) return;
        if (_reading) { _readAgain |= asked; return; }
        _reading = true;
        try
        {
            var now = await ReadAsync();
            if (_disposed || Busy) return;
            if (now == null) { if (asked) Say(NoAnswer); return; }
            if (_wanted.Length > 0)
            {
                _running = true;   // a press meanwhile is refused aloud, never sent to the page being left
                try { now = await OpenedOnAsync(now); }
                finally { _running = false; }
                if (_disposed) return;
            }
            if (!asked && _screen != null && !MustRedrawNow(_screen, now) && (KeepsMapStill(now) || Hold(now))) return;
            Show(now);
            await LoadPagesAsync(now);
        }
        catch (Exception ex) { Log.Warn("G1000", "refresh: " + ex); }
        finally
        {
            _reading = false;
            if (_readAgain && !_disposed) { _readAgain = false; _ = RefreshAsync(true); }
        }
    }

    // The list holds still while the pilot arrows through it: a rewritten row is read out in the middle of theirs (DA40G-22).
    private const int QuietMs = 2500, HoldCapMs = 5000;
    private DateTime _lastArrowAt = DateTime.MinValue, _heldSince;
    private G1000Screen? _held;

    private bool Hold(G1000Screen now)
    {
        if ((Now() - _lastArrowAt).TotalMilliseconds >= QuietMs) return false;
        if (_held == null) _heldSince = Now();
        else if ((Now() - _heldSince).TotalMilliseconds >= HoldCapMs) return false;
        _held = now;
        _holdTimer.Start();
        return true;
    }

    private static bool IsMap(G1000Screen? s) => s is { Page: "NavMapPage", Over: false, Dark: false };

    /// <summary>The Navigation Map's list is sorted anew and its words change all the time, and the screen reader reads the pilot's row
    /// again whenever its words or its place change. So it stands still while they are on it, and the last read waits for their
    /// next arrow key (<see cref="FreshenMap"/>), F5 or the range (DA40M-4).</summary>
    private bool KeepsMapStill(G1000Screen now)
    {
        if (!IsMap(now) || !ListFocused()) return false;
        _holdTimer.Stop();
        _held = now;
        return true;
    }

    /// <summary>An arrow key after a pause: the newest read first, with the pilot on the same thing, then the move, whose line is what
    /// the screen reader reads. Not between the arrows of one run down the list, which would shuffle it under them.</summary>
    private void FreshenMap()
    {
        if (IsMap(_held) && !Busy && (Now() - _lastArrowAt).TotalMilliseconds >= QuietMs) Show(_held!);
    }

    internal void HoldTick()
    {
        if (_disposed || _held is not { } held) { _holdTimer.Stop(); return; }
        if (Busy || IsMap(held) && ListFocused()) return;
        bool wait =(Now() - _lastArrowAt).TotalMilliseconds < QuietMs && (Now() - _heldSince).TotalMilliseconds < HoldCapMs;
        if (!wait) Show(held);
    }

    /// <summary>The Navigation Map changes without the polled rows changing: traffic with the aircraft parked, and the waypoints the
    /// G1000 looks up for a new range a moment after the key. So while it is the page the window is read on its own beat too.</summary>
    internal void MapTick()
    {
        if (!_disposed && IsMap(_screen)) _ = RefreshAsync(false);
    }

    /// <summary>Whether a read is another screen from the one shown: another page, window or question, other controls, or other
    /// softkeys. Those are shown at once, since Enter acts on them.</summary>
    internal static bool MustRedrawNow(G1000Screen shown, G1000Screen now) =>
        Moved(shown, now) || !shown.Softkeys.SequenceEqual(now.Softkeys)
        || !shown.Lines.Where(l => l.Id > 0).Select(l => l.Id).SequenceEqual(now.Lines.Where(l => l.Id > 0).Select(l => l.Id));

    private static bool Moved(G1000Screen a, G1000Screen b) =>
        (a.Page, a.View, a.Question, a.Over, a.Dark, a.Startup) != (b.Page, b.View, b.Question, b.Over, b.Dark, b.Startup);

    /// <summary>Shows a read, the pilot kept on their line. Says the title of a new page, or the title or question of a window that
    /// opened, once, before the selection moves, so the line is read after it. Returns those words; "" when there are none.</summary>
    /// <param name="select">The line to go to instead of the pilot's own.</param>
    private string Show(G1000Screen now, bool speak = true, int? select = null)
    {
        _held = null;
        _holdTimer.Stop();
        var before = _screen;
        int at = _place.After(before, _list.SelectedIndex, now);
        int extraAt = _extraPlace.After(before == null ? null : SecondList(before), _extra.SelectedIndex, SecondList(now));
        string news = NewsOf(before, _list.SelectedIndex, now, _place.Returned);
        _screen = now;
        if (_cameFrom is { } from && from.Opened != now.Page) _cameFrom = null;

        string caption = now.Title.Length > 0 ? $"{_title}: {now.Title}" : _title;
        if (Text != caption) Text = caption;
        if (speak && news.Length > 0) _announcer.Announce(news);

        string? empty = now.Dark ? DarkSaid : null;
        Fill(_list, now.Lines.Select(G1000Screen.Shown).ToList(), empty ?? "No lines here.", select ?? at);
        Fill(_softkeys, now.Softkeys.Select(G1000Screen.Shown).ToList(), empty ?? "No softkeys.", _softkeys.SelectedIndex);
        Fill(_extra, now.Extra.Select(G1000Screen.Shown).ToList(), empty ?? "No radios or gauges shown.", extraAt);

        int page = _pages.FindIndex(p => p.Key == (_side == "PFD" ? now.View : now.Page));
        // None for the PFD at rest, so the window that was open last can be chosen again.
        if (!_goTo.ContainsFocus && _goTo.SelectedIndex != page) _goTo.SelectedIndex = page;
        return news;
    }

    private static void Fill(DisplayListBox list, List<string> rows, string empty, int select)
    {
        if (rows.Count == 0) rows.Add(empty);
        list.SetLines(rows);
        select = Math.Clamp(select, 0, rows.Count - 1);
        if (list.SelectedIndex != select) list.SelectedIndex = select;
    }

    /// <summary>The second list as a screen of its own that never changes page, so its place is only ever followed.</summary>
    private static G1000Screen SecondList(G1000Screen screen) => screen with { Page = "", View = "", Question = "", Over = false, Lines = screen.Extra };

    private string DarkSaid => $"The {_side} is off.";

    /// <summary>The owner's words for a small window that opens over the page (2026-12-29), "" for one with no title. The checklist
    /// lists have words of their own: "Choose a checklist group".</summary>
    private static string OpenSaid(G1000Screen window) =>
        window.Opening.Length > 0 ? window.Opening : window.Title.Length > 0 ? window.Title + " page open" : "";

    private string NewsOf(G1000Screen? before, int selected, G1000Screen now, bool returned)
    {
        if (now.Dark) return before is { Dark: true } ? "" : DarkSaid;
        bool page = before == null || before.Page != now.Page || before.Dark || before.Startup != now.Startup;
        // A page that opened under a list ("Select Approach") is named once the list has gone.
        if (!now.Over) return page || before!.Over && !returned ? now.Title : "";
        if (returned || !page && !Moved(before!, now)) return "";
        if (now.Question.Length > 0) return now.Question;
        if (now.Title.Length > 0) return OpenSaid(now);
        // A list of choices has no title: it is the line it was opened from.
        return before != null && selected >= 0 && selected < before.Lines.Count
            ? G1000Screen.NameOf(before.Lines[selected]) ?? before.Lines[selected].Text : "";
    }

    private G1000Line? SelectedLine(DisplayListBox list)
    {
        var lines = _screen == null ? null : list == _extra ? _screen.Extra : _screen.Lines;
        int i = list.SelectedIndex;
        return lines != null && i >= 0 && i < lines.Count ? lines[i] : null;
    }

    /// <summary>What Enter says with no line under it: a dark screen, a page with no lines, or nothing read yet.</summary>
    private string NothingThere => _screen == null ? NoAnswer : _screen.Dark ? DarkSaid : G1000Keys.NothingToPress;

    // ------------------------------------------------------------------ pages

    /// <summary>The page box, filled once from the G1000's own table, name first: a group said first was the same word on every arrow.</summary>
    private async Task LoadPagesAsync(G1000Screen now)
    {
        if (_pages.Count > 0 || now.Dark || now.Startup) return;
        string raw = await Invoke(PagesCall);
        if (_disposed || _pages.Count > 0) return;
        _pages = raw.Split('\n').Select(l => l.Split('|')).Where(p => p.Length > 2 && p[2].Trim().Length > 0)
            .Select(p => (p[2].Trim(), p[1].Trim(), _side == "PFD" ? p[1].Trim() : $"{p[1].Trim()}, {p[0].Trim()}")).ToList();
        if (_pages.Count == 0) return;
        foreach (var page in _pages) _goTo.Items.Add(page.Label);
        _goTo.SelectedIndex = _pages.FindIndex(p => p.Key == (_side == "PFD" ? now.View : now.Page));
    }

    /// <summary>Opens the page the box settled on.</summary>
    internal void GoToTick()
    {
        // Kept until a running press is done: the box shows the page already, so there would be nothing to press again.
        if (_disposed || Busy || _goToChoice.Due(Now()) is not int i) return;
        _goToTimer.Stop();
        if (i >= 0 && i < _pages.Count) _ = GoToAsync(_pages[i].Key);
    }

    private void StepPage(bool down)
    {
        int at = _pages.FindIndex(p => p.Key == _screen!.Page);
        if (at < 0) Say(_pages.Count == 0 ? "The page list has not been read yet" : "This page is not in the page list");
        else if (down ? at == _pages.Count - 1 : at == 0) Say(down ? "Last page" : "First page");
        else _ = GoToAsync(_pages[at + (down ? 1 : -1)].Key);
    }

    // ------------------------------------------------------------------ keys

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var on = ActiveControl == _list ? _list : ActiveControl == _extra ? _extra : null;
        if (on != null || ActiveControl == _softkeys)
        {
            if (keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown)
            {
                if (on == _list) FreshenMap();
                _lastArrowAt = Now();
            }
        }

        switch (keyData)
        {
            case Keys.Alt | Keys.S: MoveFocus(_scratchpad); return true;
            case Keys.Alt | Keys.K: MoveFocus(_softkeys); return true;
            case Keys.F5:
                _lastArrowAt = DateTime.MinValue;
                _ = RefreshAsync(true);
                return true;
            case Keys.Escape:
                if (ActiveControl == _scratchpad && _scratchpad.Text.Length > 0) { ClearScratchpad(); return true; }
                if (ActiveControl is ComboBox { DroppedDown: true }) break;
                Close();
                return true;
        }
        foreach (var (_, key, hotkey) in Bezel)
        {
            if (hotkey != keyData || hotkey == Keys.None) continue;
            // Direct-To and Menu act on the line the pilot is on, as they do on the line under a sighted pilot's cursor.
            // A heading that can only be selected for its weather is no waypoint to go to.
            bool onLine = on == _list && key is "DIRECTTO" or "MENU_Push";
            PressBezel(key, onLine && SelectedLine(_list) is { Id: > 0, Dim: false } line and not { Kind: G1000Kind.Text, State: "" } ? line : null);
            return true;
        }

        if (keyData == Keys.Enter)
        {
            if (ActiveControl == _softkeys)
            {
                int i = _softkeys.SelectedIndex;
                if (_screen != null && i >= 0 && i < _screen.Softkeys.Count) _ = PressSoftkeyAsync(_screen.Softkeys[i]);
                else Say(NothingThere);
                return true;
            }
            if (ActiveControl == _scratchpad) MoveFocus(on = _acting);
            if (on == null) return base.ProcessCmdKey(ref msg, keyData);
            _acting = on;
            if (SelectedLine(on) is { } line) _ = RunAsync(G1000Keys.Enter(line, _scratchpad.Text, _side), line);
            else Say(NothingThere);
            return true;
        }

        if (on != null)
        {
            switch (keyData)
            {
                case Keys.Delete:
                    if (SelectedLine(on) is { } line) _ = RunAsync(G1000Keys.Delete(line), line);
                    else Say(NothingThere);
                    return true;
                case Keys.Space when on == _list:
                    if (SelectedLine(on) is not { } chosen) Say(NothingThere);
                    else if (G1000Keys.Selects(chosen)) SelectWaypoint(chosen);
                    else Say(chosen.Dim ? G1000Keys.Unavailable : G1000Keys.NothingToHighlight);
                    return true;
                case Keys.Back:
                    if (_screen == null) Say(NoAnswer);
                    else if (_cameFrom is { } from && !_screen.Over && _scratchpad.Text.Length == 0) _ = BackToPlanAsync(from.Page, from.Line);
                    else _ = RunAsync(G1000Keys.Backspace(_screen, _scratchpad.Text), null);
                    return true;
                // With a window open, and on the PFD, these move through the lines, so a half-finished window is never thrown away.
                case Keys.PageUp or Keys.PageDown when on == _list && _side != "PFD" && _screen is { Over: false, Dark: false, Startup: false }:
                    StepPage(keyData == Keys.PageDown);
                    return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void StopTimers()
    {
        foreach (var timer in new[] { _connectWatchdog, _holdTimer, _goToTimer, _mapTimer })
        {
            timer.Stop();
            timer.Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            StopTimers();
            _client.Dispose();
        }
        base.Dispose(disposing);
    }
}
