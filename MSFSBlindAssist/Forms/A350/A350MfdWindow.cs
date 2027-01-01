using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The A350 MFD as a window (Shift+M), at parity with the A380's MFD window (plan 25): the page's lines (A350MfdPage) in a list,
/// each in the A380 window's words with no colour (<see cref="A350MfdPage.Shown"/>), kept in place as the page refreshes. The page's
/// title is no row: it is said once as the page changes (the selection back to the first row) and stands in the window's caption.
/// Enter acts on the selected line: a field takes what is in the scratchpad box (clicked, typed on the KCCU, ENTER), anything else
/// is clicked. Letters typed while a list is open find its entry, paging it as far as needed (<see cref="TypeInList"/>).
/// Backspace presses CLR; PageUp/PageDown page a list or scroll the page ("Previous page", "Next page"); F5
/// refreshes; Alt+letter presses a KCCU page key and Alt+Shift+F SEC (<see cref="PressHotkey"/>), each a key the cockpit's KCCU
/// has and nothing else [A350-28]; Alt+N, the NOTEPAD key, is followed by "Notepad open" or "Notepad closed" as the display shows
/// it (<see cref="NotepadKeyAsync"/>). A new scratchpad message is spoken (<see cref="A350MfdWindowMessages"/>, handed over with the
/// background's call-outs as the window opens and closes). The side box chooses the captain's or the first officer's MFD and KCCU.
/// </summary>
public sealed class A350MfdWindow : Form
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>Alt+letter KCCU page keys (A380 letters where the A380 has the page), each a key the cockpit's KCCU has
    /// (<see cref="A350Kccu.CockpitKeys"/>) and never one it lacks (<see cref="A350Kccu.LeftoverKeys"/>) [A350-28]: the owner,
    /// 2026-11-27, "the buttons in this window should faithfully represent the buttons that also exist in the real aircraft". PROG
    /// (Alt+G), DATA (Alt+O), MENU (Alt+U), FUEL (Alt+L), AIRPORT (Alt+B) and REF (Alt+Y) left that day, and Alt+D, which pressed
    /// the aircraft's DIR, presses the cockpit's DIR_TO (the same page, live that day). Alt+P is no key: no KCCU key opens a
    /// progress page, and a shortcut that clicked through the menus to POSITION/REPORT was taken out at the owner's word.</summary>
    internal static readonly IReadOnlyDictionary<Keys, string> PageKeys = new Dictionary<Keys, string>
    {
        [Keys.I] = "INIT", [Keys.F] = "FPLAN", [Keys.E] = "PERF", [Keys.R] = "RADNAV",
        [Keys.D] = "DIR_TO", [Keys.A] = "ATC", [Keys.V] = "SURV", [Keys.C] = "CLR",
        [Keys.T] = "DEST", [Keys.M] = "MAILBOX", [Keys.K] = "CL_MENU", [Keys.N] = "NOTEPAD",
        [Keys.X] = "ESC",
        // Alt+S is the scratchpad, as in the A380's MFD window (plan 25): the OIS key is Alt+W.
        [Keys.W] = "OIS",
    };

    /// <summary>Alt+Shift+letter KCCU page keys: SEC on F, SEC F-PLN's key in the A320's, the Fenix's and the MD-11's windows. It
    /// stood on Alt+P, the A380 window's letter, until 2026-11-27.</summary>
    internal static readonly IReadOnlyDictionary<Keys, string> ShiftPageKeys = new Dictionary<Keys, string> { [Keys.F] = "SEC" };

    /// <summary>The page buttons (plan 09 Task 1, the A380 window's two rows), each with the hotkey it presses
    /// (<see cref="PressHotkey"/>: a button does what its key does) and carrying that key's letter as its mnemonic; the window's
    /// other Alt letters (N, X, W) stay keys. Every button is a key of the cockpit's KCCU: none walks the MFD's menus, and a page
    /// with no key has no button [A350-28]. SEC has no letter free to underline (S is the scratchpad, E PERF, C CLR): its
    /// button says its key as its description. Name is the accessible name, set only where the text carries its Alt letter in
    /// brackets (a screen reader would read "C/L MENU (K)"); null elsewhere, as a name shadows the text.</summary>
    internal static readonly IReadOnlyList<(string Text, Keys Hotkey, string? Name)> PageButtons = new (string, Keys, string?)[]
    {
        ("&INIT", Keys.Alt | Keys.I, null), ("&F-PLN", Keys.Alt | Keys.F, null), ("P&ERF", Keys.Alt | Keys.E, null),
        ("&RAD NAV", Keys.Alt | Keys.R, null), ("SEC", Keys.Alt | Keys.Shift | Keys.F, null),
        ("&DIR", Keys.Alt | Keys.D, null), ("&ATC", Keys.Alt | Keys.A, null), ("SUR&V", Keys.Alt | Keys.V, null),
        ("&CLR", Keys.Alt | Keys.C, null), ("&MAILBOX", Keys.Alt | Keys.M, null), ("C/L MENU (&K)", Keys.Alt | Keys.K, "C/L MENU"),
        ("DES&T", Keys.Alt | Keys.T, null),
    };

    /// <summary>What SEC's button says after its name, as it has no underlined letter for the reader to say.</summary>
    internal const string SecKeySaid = "Alt+Shift+F";

    /// <summary>Control+arrow presses the KCCU's own arrows (F-PLN line by line, a list's options).</summary>
    internal static readonly IReadOnlyDictionary<Keys, string> ArrowKeys = new Dictionary<Keys, string>
    {
        [Keys.Control | Keys.Up] = "UP", [Keys.Control | Keys.Down] = "DOWN", [Keys.Control | Keys.Left] = "LEFT", [Keys.Control | Keys.Right] = "RIGHT",
    };

    private readonly Func<int, A350DrawCapture?> _latest;
    private readonly Func<int, Task<A350DrawCapture?>> _drawNow;
    private readonly Func<int, bool> _isDark;
    private readonly Func<int, string?> _noDisplay, _where;
    private readonly Func<string?> _crash, _refused;
    private readonly A350MfdInput _input;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly DisplayListBox _list;
    private readonly TextBox _scratchpad;
    private readonly ComboBox _side, _goTo;
    private readonly A350SettledChoice _goToChoice = new(TimeSpan.FromMilliseconds(350));
    private System.Windows.Forms.Timer? _goToTimer;
    private IntPtr _previousWindow;
    /// <summary>The page's lines as read, the title among them (what the page's change, a menu's opening and the messages are
    /// judged on); <see cref="_listed"/>: the list's rows, the same lines without the title.</summary>
    private IReadOnlyList<MfdLine> _lines = Array.Empty<MfdLine>(), _listed = Array.Empty<MfdLine>();
    private readonly A350MfdWindowMessages _messages;
    private readonly Action<string?>? _closed;
    private readonly Action? _openMailbox;
    private readonly A350ShownCapture _shown = new();
    private System.Windows.Forms.Timer? _timer;
    private bool _busy;
    private readonly HashSet<string> _refreshFailures = new();

    /// <param name="latest">A side's MFD's latest own capture (0 the captain's, 1 the first officer's), in its own coordinates.</param>
    /// <param name="drawNow">A side's MFD's own capture from a fresh read.</param>
    /// <param name="isDark">Whether a side's screen is dark (0 the captain's, 1 the first officer's).</param>
    /// <param name="backgroundAgreed">The background's agreed read of the captain's FMS message line as the window opens
    /// (<see cref="A350PfdMonitor.MfdWindowOpening"/>): a message it does not hold is said on the window's first read.</param>
    /// <param name="closed">Called as the window closes with its last read of the captain's message line, for the
    /// background (<see cref="A350PfdMonitor.MfdWindowClosed"/>).</param>
    /// <param name="openMailbox">Opens the mailbox window: the KCCU's MAILBOX key moves the cursor to a screen this window does not read.</param>
    /// <param name="noDisplay">What a side's screen reading says while it shows no display and is not dark (shown on no screen, its
    /// unit starting): the status display's own words (IniBuildsA350Definition.NoDisplayWords), null otherwise.</param>
    /// <param name="where">Where a side's MFD is shown when that is not its home unit (its reading's words, "On the outer left
    /// screen."), null otherwise: the list's first line.</param>
    /// <param name="crash">The aircraft's crash window's sentence while it shows (<see cref="A350DisplayFeed.Crash"/>): ahead of the rest.</param>
    /// <param name="refused">The display reader's refusal while it refuses the installed A350 (<see cref="A350DisplayFeed.Refused"/>):
    /// said in place of "not available yet".</param>
    public A350MfdWindow(Func<int, A350DrawCapture?> latest, Func<int, Task<A350DrawCapture?>> drawNow, Func<int, bool> isDark,
        A350MfdInput input, ScreenReaderAnnouncer announcer, string? backgroundAgreed = null, Action<string?>? closed = null, Action? openMailbox = null,
        Func<int, string?>? noDisplay = null, Func<int, string?>? where = null, Func<string?>? crash = null, Func<string?>? refused = null)
    {
        _crash = crash ?? (() => null);
        _refused = refused ?? (() => null);
        _latest = latest;
        _drawNow = drawNow;
        _isDark = isDark;
        _noDisplay = noDisplay ?? (_ => null);
        _where = where ?? (_ => null);
        _input = input;
        _announcer = announcer;
        _messages = new A350MfdWindowMessages(backgroundAgreed);
        _closed = closed;
        _openMailbox = openMailbox;

        Text = Caption;
        Size = new Size(820, 620);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _side = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Side", TabIndex = 0 };
        _side.Items.AddRange(new object[] { "Captain", "First officer" });
        _side.SelectedIndex = 0;
        _side.SelectedIndexChanged += (s, e) => _ = RefreshAsync(false);

        // Every page the menus reach (plan 09 Task 1, the A380 window's list), taken once the arrowing has settled.
        _goTo = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Go to MFD page", TabIndex = 1 };
        foreach (var p in A350MfdPages.All) _goTo.Items.Add(p.Label);
        _goTo.SelectionChangeCommitted += (s, e) =>
        {
            _goToChoice.Changed(_goTo.SelectedIndex, DateTime.UtcNow);
            _goToTimer ??= NewGoToTimer();
            _goToTimer.Start();
        };

        _list = new DisplayListBox
        {
            Dock = DockStyle.Fill, Font = new Font("Consolas", 11), TabIndex = 2, AccessibleName = "MFD display",
            AccessibleDescription = ListDescription,
        };
        _list.SetText("Loading the MFD...");
        // What types without a key of its own (an on-screen keyboard, a sign) with a list open: the list's entries alone too [A350-61].
        _list.KeyPress += (s, e) =>
        {
            if (!A350MfdListSearch.IsOpen(_listed)) return;
            if (_searching) _searchStopped = true;
            else if (char.IsAsciiLetterOrDigit(e.KeyChar)) TypeInList(e.KeyChar);
            e.Handled = true;
        };

        _scratchpad = new TextBox
        {
            Dock = DockStyle.Bottom, TabIndex = 3, AccessibleName = "Scratchpad: type, then Enter on a field",
            AccessibleDescription = "Enter sends it to the selected line's field. Escape clears it. Alt plus S comes back here.",
        };
        var pageButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 4, WrapContents = true };
        foreach (var (text, hotkey, name) in PageButtons)
        {
            var button = new Button { Text = text, AutoSize = true, TabIndex = pageButtons.Controls.Count };
            if (name != null) button.AccessibleName = name;
            if (!text.Contains('&')) button.AccessibleDescription = SecKeySaid;
            button.Click += (s, e) => PressHotkey(hotkey);
            pageButtons.Controls.Add(button);
        }
        _scratchpad.KeyDown += async (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            _list.Focus();
            await ActivateAsync();
        };

        Controls.Add(_list);
        Controls.Add(_scratchpad);
        Controls.Add(pageButtons);
        Controls.Add(_goTo);
        Controls.Add(_side);

        // The first control focused as the window is shown: a Focus() in Load runs before the window is visible and does nothing,
        // so focus fell to the first in the tab order, the Side box. The tab order itself is unchanged.
        ActiveControl = _list;

        Load += async (s, e) =>
        {
            await RefreshAsync(false);
            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += async (s2, e2) => { if (RefreshesBySecond) await RefreshAsync(false); };
            _timer.Start();
        };
    }

    /// <summary>The list that shows the MFD's page.</summary>
    internal DisplayListBox DisplayList => _list;

    /// <summary>Shows the window, or brings the open one forward, with focus on the list, as the other display windows do: a second
    /// Shift+M puts the pilot back on the MFD's list.</summary>
    public void ShowForm() => _previousWindow = A350WindowOpening.Show(this, _previousWindow, _list);

    private int Side => _side.SelectedIndex < 0 ? 0 : _side.SelectedIndex;

    /// <summary>The list's keys, as the A380 window's list says its own.</summary>
    internal const string ListDescription = "Enter acts on the line; a field takes the scratchpad. Backspace clears, Delete clears a field, "
        + "Control plus an arrow moves the KCCU cursor, PageUp and PageDown previous and next page, F5 refreshes, "
        + "Alt plus a letter presses a page key, Alt plus Shift plus F is SEC, Alt plus S the scratchpad.";

    /// <summary>Said in place of a press while a run of several goes on (a "Go to MFD page", a list paging, a list box's entry).</summary>
    internal const string StillBusy = "The MFD is still busy; press it again";

    private const string Caption = "A350 MFD";

    /// <summary>What the list shows for a page drawn with its title alone (half drawn): the MFD has power, so never "off".</summary>
    internal const string NoLines = "No lines on this page.";

    /// <summary>What the list shows for a capture with no lines and no reading's words: 1.2.8's empty MFD half, a screen with no
    /// power. On 2.0.0 such a screen reads dark or with its reading's words, so no reading reaches it. The one dark sentence of
    /// every A350 window (fix wave item 10).</summary>
    internal const string NoPower = Aircraft.IniBuildsA350Definition.DarkScreen;

    private System.Windows.Forms.Timer NewGoToTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += async (s, e) =>
        {
            if (_goToChoice.Due(DateTime.UtcNow) is not int i) return;
            timer.Stop();
            if (i >= 0 && i < A350MfdPages.All.Count) await GoToAsync(A350MfdPages.All[i]);
        };
        return timer;
    }

    /// <summary>Opens a page of the "Go to MFD page" list: its key where one opens it, else its menu clicks; a list item drawn grey
    /// (not offered in this phase) is said and nothing more is pressed, the open list closed. The list alone walks the menus: no
    /// key or button of the window does [A350-28].</summary>
    private async Task GoToAsync(A350MfdPageNav page)
    {
        if (Refused()) return;
        if (_input.Busy)
        {
            _announcer.AnnounceImmediate(GoToBusy);
            return;
        }
        if (page.KccuKey != null)
        {
            PressKey(page.KccuKey);
            return;
        }
        if (!BeginRun()) return;
        bool pressed;
        try { pressed = await WalkMenusAsync(page, Side); }
        finally { EndRun(); }
        if (pressed) await AfterActionAsync();
    }

    private const string GoToBusy = "The MFD is still busy with the last entry; choose the page again";

    /// <summary>The menu clicks to a page, on the side they began on whatever the Side box says meanwhile. They stop, and that is
    /// said, at the first click that was not made, a busy MFD's too: the next one would land on the page, where no menu is open. They
    /// stop without a word once the window is closed. True when the page is to be read again.</summary>
    private async Task<bool> WalkMenusAsync(A350MfdPageNav page, int side)
    {
        for (int i = 0; i < page.MenuClicks.Count; i++)
        {
            var (x, y) = page.MenuClicks[i];
            // The last click is a list's item: only when it is drawn and offered.
            if (i == page.MenuClicks.Count - 1 && i >= 3)
            {
                var cap = await _drawNow(side);
                if (IsDisposed) return false;
                if (cap is { Ok: true } && !A350MfdPages.Offered(A350MfdShapes.ReadCapture(cap), x, y))
                {
                    await _input.ActAsync(side, 400, 600, null);   // a click off the list closes it
                    _announcer.AnnounceImmediate(page.Label + " not available");
                    return true;
                }
            }
            var outcome = await _input.ActAsync(side, x, y, null);
            if (IsDisposed) return false;
            if (outcome != MfdAction.Done)
            {
                _announcer.AnnounceImmediate(outcome == MfdAction.Busy ? GoToBusy : RefusalSaid(outcome));
                return false;
            }
            await Wait(700);
            if (IsDisposed) return false;
        }
        return true;
    }

    /// <summary>A run of several presses goes on (<see cref="BeginRun"/>), the waits between them too; <see cref="_turn"/> is the
    /// KCCU kept for it [A350-54].</summary>
    private bool _running;
    private IDisposable? _turn;

    /// <summary>Says why the window presses nothing now, a run of its own going on or another window at the KCCU [A350-54]; false when
    /// it may press. Never a silent drop: a run lasts seconds, and the pilot hears nothing of it.</summary>
    private bool Refused()
    {
        if ((_running ? StillBusy : _input.HeldElsewhere) is not { } why) return false;
        _announcer.AnnounceImmediate(why);
        return true;
    }

    /// <summary>Begins a run of several presses, to be ended by <see cref="EndRun"/>: until then no other key or line of the window
    /// presses anything among them. False when it cannot begin, said unless a single action of the window's is what runs.</summary>
    private bool BeginRun()
    {
        if (Refused() || _input.Hold() is not { } turn) return false;
        (_running, _turn) = (true, turn);
        return true;
    }

    private void EndRun()
    {
        _running = false;
        _turn?.Dispose();
        _turn = null;
    }

    /// <summary>The side <see cref="_lines"/> were read for: Enter acts only on lines of the side the box shows.</summary>
    private int _linesSide;

    /// <summary>A refresh asked for while one runs (the side changed mid-draw), run once that one ends: the running one may
    /// keep the last good page, so without it the lines stayed the other side's (review 2026-10-29).</summary>
    private bool _refreshAgain, _refreshAgainNow;

    /// <summary>Where the pilot stood when the question shown came up (<see cref="A350MfdPage.AskedFrom"/>).</summary>
    private A350LinePlace? _askedFrom;

    /// <summary>The key pressed last, for as long as its rows may take to come, and the key the rows now shown were opened by
    /// (<see cref="A350MfdPage.KeysRows"/>).</summary>
    private (MfdLine Line, DateTime Until)? _pressed;
    private MfdLine? _rowsLeftBy;

    /// <summary>The line the menu now shown was opened from (<see cref="A350MfdPage.MenuFrom"/>).</summary>
    private A350LinePlace? _menuFrom;

    /// <summary>The key whose list closed under the pilot, and until when the form it opens may still come (<see cref="A350MfdPage.LateForm"/>).</summary>
    private (MfdLine Key, DateTime Until)? _formOf;

    private async Task RefreshAsync(bool now)
    {
        if (IsDisposed) return;
        if (_busy)
        {
            _refreshAgain = true;
            _refreshAgainNow |= now;
            return;
        }
        _busy = true;
        try
        {
            // A failed draw (a torn reading: no texts) is no page: keep to the last good one, never
            // "off", which only a good, empty draw means; the monitor's latest from before a fresh draw is older than it.
            int side = Side;
            var cap = now ? await _drawNow(side) : null;
            if (cap is { Ok: true }) _shown.Fresh(_latest(side));
            else
            {
                cap = _latest(side);
                if (_shown.Superseded(cap)) return;
            }
            if (IsDisposed) return;
            var before = _lines;
            // The pilot's own line, named before the list changes under it.
            int? on = _list.SelectedIndex >= 0 && _list.SelectedIndex < _listed.Count ? before.ToList().IndexOf(_listed[_list.SelectedIndex]) : null;
            if (_linesSide != side) (_rowsLeftBy, _pressed) = (null, null);   // the other MFD's rows are not what a key brought
            (_lines, _listed, var shown) = PageLines(cap, _isDark(side), _linesSide == side ? before : null, _noDisplay(side), _where(side), _crash(),
                cap == null ? _refused() : null);
            _linesSide = side;
            _list.SetLines(shown);
            // The title is no row: the caption holds it, for a pilot who asks the window's name.
            string caption = A350MfdPage.PageTitle(_lines) is { } pageTitle ? $"{Caption}: {A350MfdWording.Speak("title", pageTitle)}" : Caption;
            if (Text != caption) Text = caption;
            // A new page says its title once and takes the selection to its own first line, below the title bar: the frame above
            // it (the system's menu, the flight number, the FMS's four menus or a system's page keys) is the same on every page
            // and stays listed, above (the owner, 2026-11-27: landing on it made every page start six rows early). The window's
            // first read is a new page to the pilot too; its title is the window's own, so nothing is said.
            string? title = A350MfdPage.PageJustChanged(before, _lines);
            if (title != null) _announcer.Announce(A350MfdWording.Speak("title", title));
            if ((title != null || before.Count == 0 && _lines.Count > 0) && _list.Items.Count > 0)
                _list.SelectedIndex = ListedIndex(_lines, A350MfdPage.FirstBelowTitle(_lines)) is int below && below < _list.Items.Count ? below : 0;
            else if (ListedIndex(_lines, A350MfdPage.BodyCame(before, _lines, on)) is int body && body < _list.Items.Count)
                _list.SelectedIndex = body;
            // A menu that has just opened takes the selection to its first item, where a sighted pilot looks.
            if (ListedIndex(_lines, A350MfdPage.MenuJustOpened(before, _lines)) is int first && first < _list.Items.Count)
                _list.SelectedIndex = first;
            // A list the pilot picked from has closed: back on the control that opened it, which shows the pick.
            else if (A350MfdPage.MenuJustClosed(before, _lines, on) is int closed && ListedIndex(_lines, closed) is int opener && opener < _list.Items.Count)
            {
                _list.SelectedIndex = opener;
                _formOf = (_lines[closed], DateTime.UtcNow.AddSeconds(3));
            }
            // A menu that hangs from nothing it names: back on the line it was opened from.
            else if (ListedIndex(_lines, A350MfdPage.MenuLeft(before, _lines, on, _menuFrom)) is int left && left < _list.Items.Count)
                _list.SelectedIndex = left;
            // The form that list opens, drawn a reading later: its first line.
            else if (_formOf is { } formOf && DateTime.UtcNow < formOf.Until
                && ListedIndex(_lines, A350MfdPage.LateForm(before, _lines, on, formOf.Key)) is int form && form < _list.Items.Count)
            {
                _list.SelectedIndex = form;
                _formOf = null;
            }
            // The aircraft's question the pilot answered is gone: back on the row it was asked from.
            else if (ListedIndex(_lines, A350MfdPage.QuestionJustClosed(before, _lines, on, _askedFrom)) is int asked && asked < _list.Items.Count)
                _list.SelectedIndex = asked;
            // A request's form gone under the pilot: on to the menu of requests. Passed to the mailbox, nothing else on the page says so.
            else if (ListedIndex(_lines, A350MfdPage.RequestGone(before, _lines, on)) is int menu && menu < _list.Items.Count)
            {
                if (A350MfdPage.PassesToMailbox(before[on!.Value])) _announcer.Announce("Passed to the mailbox");
                _list.SelectedIndex = menu;
            }
            // The key pressed has gone and other rows stand in its place: on the first of them, or back on the key they were left by.
            else if (title == null && _pressed is { } key && DateTime.UtcNow < key.Until && A350MfdPage.KeysRows(before, _lines, on, key.Line, _rowsLeftBy) is int came
                && ListedIndex(_lines, came) is int row && row < _list.Items.Count)
            {
                _list.SelectedIndex = row;
                (_rowsLeftBy, _pressed) = (_lines[came] == _rowsLeftBy ? null : key.Line, null);   // back where they came from: the way starts anew
            }
            // A key whose words other keys of the page share: by its place, never another one's.
            else if (title == null && ListedIndex(_lines, A350MfdPage.OneOfSeveral(before, _lines, on)) is int own && own < _list.Items.Count
                && own != _list.SelectedIndex)
                _list.SelectedIndex = own;
            if (title != null) (_rowsLeftBy, _pressed) = (null, null);
            _askedFrom = A350MfdPage.AskedFrom(_askedFrom, before, _lines, on, _menuFrom);
            _menuFrom = A350MfdPage.MenuFrom(_menuFrom, before, _lines, on);
            // The FMS message, in the scratchpad or, on the checklists, in its place: said as it appears.
            if (_messages.Observe(_lines, _linesSide) is { } message)
                _announcer.Announce(message);
        }
        catch (Exception ex)
        {
            // Best-effort: the last good page stays; each distinct failure once a window, so a report can name it.
            if (_refreshFailures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "MFD window refresh: " + ex);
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

    /// <summary>The page's lines, the list's rows (what Enter acts on: the lines without the title, which the A380's window says
    /// rather than lists) and what the list shows, one per row: a dark screen shows dark, with nothing to click, as the status
    /// display reads it; with no capture (none yet, or none young enough) there is nothing to click either (review 2026-10-29:
    /// Enter clicked where the last page had its fields). A line a torn text left unreadable keeps its reading from
    /// <paramref name="before"/>, the same side's last lines. <paramref name="cap"/> is the side's MFD's own capture. A capture
    /// with no lines shows <paramref name="noDisplay"/>, the screen reading's own words while it shows no display (shown on no
    /// screen, its unit starting: what the status display says), else <see cref="NoPower"/>. <paramref name="where"/>, the reading's
    /// words for an MFD shown away from its home unit ("On the outer left screen.", plan v2-03 Task 5), is the first line, as the
    /// status display says it, with nothing to press on it. <paramref name="crash"/>, the aircraft's crash window's sentence while it
    /// shows, comes before all of it, a line with nothing to press on it too ([A350-35]); with no lines it heads what the list shows alone.
    /// With no capture, <paramref name="refused"/>, the display reader's refusal while it refuses the A350, stands in place of "not
    /// available yet" (final review I1).</summary>
    internal static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<MfdLine> Listed, IReadOnlyList<string> Shown) PageLines(A350DrawCapture? cap,
        bool dark, IReadOnlyList<MfdLine>? before = null, string? noDisplay = null, string? where = null, string? crash = null,
        string? refused = null)
    {
        if (cap == null)
            return (Array.Empty<MfdLine>(), Array.Empty<MfdLine>(),
                A350DisplayRows.Headed(crash, new[] { refused ?? Aircraft.IniBuildsA350Definition.NotAvailableYet }));
        if (dark)
            return (Array.Empty<MfdLine>(), Array.Empty<MfdLine>(), A350DisplayRows.Headed(crash, new[] { Aircraft.IniBuildsA350Definition.DarkScreen }));
        var lines = A350MfdPage.KeepReadable(before?.Where(l => !IsWhereLine(l) && !IsCrashLine(l)).ToList() ?? new List<MfdLine>(), A350MfdShapes.ReadCapture(cap));
        if (lines.Count == 0)
            return (lines, lines, A350DisplayRows.Headed(crash, new[] { noDisplay ?? NoPower }));
        var listed = lines.Where(l => l.Kind != "title").ToList();
        var shown = listed.Count == 0 ? new List<string> { NoLines } : listed.Select(A350MfdPage.Shown).ToList();
        if (where != null)
        {
            var whereLine = new MfdLine(WhereKind, where, -1, -1);
            shown.Insert(0, where);
            lines = lines.Prepend(whereLine).ToList();
            listed.Insert(0, whereLine);
        }
        var (headedLines, headedShown) = A350DisplayRows.Headed(crash, lines, shown);
        var (headedListed, _) = A350DisplayRows.Headed(crash, listed, shown);
        return (headedLines, headedListed, headedShown);
    }

    /// <summary>The first line's kind when it says where the MFD is shown: read, never pressed, no MFD text.</summary>
    internal const string WhereKind = "text";

    private static bool IsWhereLine(MfdLine l) => l.Kind == WhereKind && l.ClickX < 0 && l.ClickY < 0 && l.Spoken.StartsWith("On the ", StringComparison.Ordinal);

    /// <summary>The crash window's line (<see cref="A350DisplayRows.CrashLine"/>): no reader's line, so never kept as one.</summary>
    private static bool IsCrashLine(MfdLine l) => l == A350DisplayRows.CrashLine(l.Spoken);

    /// <summary>A line's row in the list (<see cref="PageLines"/>' Listed): one less after the title, which has none.</summary>
    internal static int? ListedIndex(IReadOnlyList<MfdLine> lines, int? lineIndex)
    {
        if (lineIndex is not int i || i < 0 || i >= lines.Count || lines[i].Kind == "title") return null;
        return i - lines.Take(i).Count(l => l.Kind == "title");
    }

    /// <summary>The waits between an action and the read after it; tests replace it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, Task> Wait { get; set; } = Task.Delay;

    private async Task AfterActionAsync()
    {
        await Wait(600);
        await RefreshAsync(true);
    }

    /// <summary>An entry is being typed into its field: the timer's reads wait, for they would read it half typed. Counted, as Enter on
    /// another line during one entry's reads begins an action of its own, whose end is not the entry's.</summary>
    private bool Entering => _entries > 0;
    private int _entries;

    /// <summary>The read after an entry: the A350 types it a key a frame, so at a busy airport's frame rate a read 600 ms on still
    /// found it half typed ("OAT: 2", then "OAT: +27"; "BARO: 21", then "216"; flown 2026-12-23). The page is shown once two reads
    /// in a row agree on the field, or after the fifth. A field that still reads as before is given four reads. Returns what to say of an
    /// entry the FMS did not take (<see cref="A350MfdClear.NotTaken"/>), else null.</summary>
    private async Task<string?> AfterEntryAsync(int side, MfdLine field, string typed)
    {
        string? before = null, notTaken = null;
        for (int read = 0; read < 5; read++)
        {
            if (await ReadAfterAsync(side) is not { } lines) return null;   // the side changed, the window closed, or no good read
            var line = lines.FirstOrDefault(l => l.Kind == field.Kind && Math.Abs(l.ClickX - field.ClickX) < 1 && Math.Abs(l.ClickY - field.ClickY) < 1);
            notTaken = A350MfdClear.NotTaken(field, line, typed);
            if (line?.Spoken == before && read > (notTaken == null ? 0 : 2)) break;
            before = line?.Spoken;
        }
        return notTaken;
    }

    /// <summary>Whether Enter on a row clicks the MFD at its click point: never a line with no place on the screen (the not-readable
    /// line, read and never clicked), nor a dimmed key or list item.</summary>
    internal static bool Acts(MfdLine line) => A350MfdPage.HasClickPoint(line) && !A350MfdWording.IsUnavailable(line);

    /// <summary>What Enter on a row says when it clicks nothing (<see cref="Acts"/> false), else null: a line with no place on the
    /// screen has nothing to press, as the ND window says of its own such lines; a dimmed key or list item is unavailable.</summary>
    internal static string? Refusal(MfdLine line) =>
        !A350MfdPage.HasClickPoint(line) ? "Nothing to press on this line"
        : A350MfdWording.IsUnavailable(line) ? "Unavailable"
        : null;

    /// <summary>What Enter says on an entry field (the MFD's and the ND's plain text boxes) while the entry box is empty, else null. Such
    /// a press is never sent: a click with nothing to type only puts the field in edit mode, where it switches the side's MFD mouse off
    /// [A350-18], so the next press would be dropped and the next typed entry would land in that field (the owner, 2026-11-21).
    /// Never a list box: with nothing typed, Enter opens its list [A350-21].</summary>
    internal static string? EmptyEntryRefusal(MfdLine line, string typed) =>
        line.Kind is "field" or "scratchpad" && line.ListX == null && typed.Length == 0 ? "Type the entry first" : null;

    /// <summary>What a click or an entry came to, said when it did not go through; true when it did.</summary>
    private bool Went(MfdAction outcome, string typed = "")
    {
        switch (outcome)
        {
            case MfdAction.Busy:
                return false;   // the action running already says how it went
            case MfdAction.NoKey:
                _announcer.AnnounceImmediate("The KCCU has no key for a character in " + typed);
                return false;
            case MfdAction.Unreachable or MfdAction.MouseOff or MfdAction.Dark or MfdAction.NotShown or MfdAction.HeldElsewhere:
                _announcer.AnnounceImmediate(RefusalSaid(outcome));   // nothing was sent: the box keeps its text
                return false;
        }
        return true;
    }

    /// <summary>What a refused click says: the input's own words for it (the display dark, on no screen, moved, the screens or the
    /// mouse switch not reached), else the outcome's general words.</summary>
    private string RefusalSaid(MfdAction outcome) => _input.LastRefusal ?? outcome switch
    {
        MfdAction.MouseOff => A350MfdInput.MouseOffSaid,
        MfdAction.Dark => "The MFD is dark.",
        MfdAction.NotShown => "The MFD is not shown on any screen.",
        _ => A350DisplayClicker.UnreachableSaid,
    };

    /// <summary>Enter on a list box [A350-21]. With nothing typed it opens the box's list (or closes it, open): a click on its arrow,
    /// as a sighted pilot's, and the list's entries then read as buttons to press. With a text typed it is typed into the box's text
    /// box as before, which a box that takes any name takes (DIRECT TO's); a box that then still shows another value takes a choice
    /// of its list alone (OFFSET's END WPT), so the list is opened and the entry of that name clicked, or, with none, the list closed
    /// again and that said.</summary>
    private async Task ActOnListBoxAsync(MfdLine box, float listX, string typed)
    {
        int side = Side;
        if (typed.Length == 0)
        {
            if (Went(await _input.ActAsync(side, listX, box.ClickY, null)))
                await AfterActionAsync();
            return;
        }
        if (!BeginRun()) return;
        try
        {
            if (!await EnterInListBoxAsync(side, box, listX, typed)) return;
        }
        finally { EndRun(); }
        await RefreshAsync(true);
    }

    /// <summary>The typed entry of <see cref="ActOnListBoxAsync"/>, its presses one run; false when nothing was sent.</summary>
    private async Task<bool> EnterInListBoxAsync(int side, MfdLine box, float listX, string typed)
    {
        if (!Went(await _input.ActAsync(side, box.ClickX, box.ClickY, typed), typed)) return false;
        _scratchpad.Clear();
        _announcer.Announce(typed);   // the entry said back as it is sent, as the A380 window says it
        if (await ReadAfterAsync(side) is { } entered && A350MfdListBox.NotTaken(entered, box, typed)
            && Went(await _input.ActAsync(side, listX, box.ClickY, null)))
        {
            if (await ReadAfterAsync(side) is { } opened)
            {
                if (A350MfdListBox.EntryFor(opened, box, typed) is { } entry)
                    await PickEntryAsync(side, entry);
                else if (A350MfdListBox.Entries(opened, box).Count > 0)
                {
                    // No entry of that name: the list is closed again, as it was found, and the pilot told (a refusal always speaks).
                    Went(await _input.ActAsync(side, listX, box.ClickY, null));
                    _announcer.AnnounceImmediate(typed + " is not in the list");
                }
                else
                    _announcer.AnnounceImmediate(typed + " not entered: the list did not open");
            }
            await Wait(600);
        }
        return true;
    }

    /// <summary>The side's page from a draw of its own, once the aircraft has taken the last action; null when that draw failed, the
    /// window closed or its side changed. What a list box's next click depends on is asked of this, never of the window's last
    /// lines: a refresh already running leaves those a page behind (<see cref="RefreshAsync"/> returns at once), and a click placed
    /// by them would land on the page that followed.</summary>
    private async Task<IReadOnlyList<MfdLine>?> ReadAfterAsync(int side)
    {
        await Wait(600);
        var cap = await _drawNow(side);
        return cap is { Ok: true } && !IsDisposed && Side == side ? A350MfdShapes.ReadCapture(cap) : null;
    }

    private async Task ActivateAsync()
    {
        if (Refused()) return;
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _listed.Count) return;
        if (_linesSide != Side)
        {
            // The list still shows the other side's page (its refresh is on its way): its places are not this side's.
            _announcer.AnnounceImmediate("The list was the other side's MFD; reading this side's now");
            await RefreshAsync(false);
            return;
        }
        var line = _listed[i];
        // A dimmed key or list item does nothing for a sighted pilot either (the A380 window's "Unavailable"); a grey field still
        // takes an entry, and the FMS says if it refuses it.
        if (!Acts(line))
        {
            // (A line with no click point is read only: nothing is clicked, and Enter says there is nothing to press.)
            if (Refusal(line) is { } refusal) _announcer.AnnounceImmediate(refusal);
            return;
        }
        string typed = _scratchpad.Text.Trim();
        if (line.ListX is float listX)
        {
            await ActOnListBoxAsync(line, listX, typed);
            return;
        }
        if (EmptyEntryRefusal(line, typed) is { } typeFirst)
        {
            _announcer.AnnounceImmediate(typeFirst);   // a field clicked with nothing to type would only be left in focus [A350-18]
            return;
        }
        if (A350MfdListSearch.IsEntry(line))
        {
            if (!BeginRun()) return;
            try { if (!await PickEntryAsync(Side, line)) return; }
            finally { EndRun(); }
            await AfterActionAsync();
            return;
        }
        bool types = line.Kind is "field" or "scratchpad" && typed.Length > 0;
        string? notTaken = null;
        int side = Side;
        var before = _lines;
        if (types) _entries++;
        else _pressed = (line, DateTime.UtcNow.AddSeconds(5));
        try
        {
            if (!Went(await _input.ActAsync(side, line.ClickX, line.ClickY, types ? typed : null), typed)) return;
            if (types)
            {
                _scratchpad.Clear();
                _announcer.Announce(A350MfdClear.EntrySaid(line, typed));   // said back as it is sent, as the A380 window says it
                notTaken = await AfterEntryAsync(side, line, typed);
            }
        }
        finally { if (types) _entries--; }
        if (A350MfdPage.IsStepKey(line)) await SayStepAsync(side, before);
        else if (!types) await AfterActionAsync();
        else if (!IsDisposed)
        {
            await RefreshAsync(true);   // says the FMS's message, where it has one for the refusal
            if (notTaken != null && !IsDisposed && Side == side) _announcer.Announce(notTaken);
        }
    }

    /// <summary>What a step or scroll key says when the page stays as it was.</summary>
    internal const string NoStepSaid = "No change";

    /// <summary>After a step or scroll key: what it brought up, said once the page shows it. The selection stays on the key, to press on.</summary>
    private async Task SayStepAsync(int side, IReadOnlyList<MfdLine> before)
    {
        for (int read = 0; read < 3; read++)
        {
            await AfterActionAsync();
            if (IsDisposed || Side != side) return;
            if (_linesSide != side || A350MfdPage.SteppedTo(before, _lines) is not { } now) continue;
            _announcer.Announce(string.Join(", ", now.Select(l => A350MfdWording.Speak(l.Kind, l.Spoken))));
            return;
        }
        _announcer.Announce(NoStepSaid);
    }

    /// <summary>After a field was cleared: what it reads as now, said once the page shows it; three reads that show it as it was say so.
    /// Said after an FMS message the clear brought up, never over it.</summary>
    private async Task SayClearedAsync(int side, MfdLine field)
    {
        for (int read = 0; read < 3; read++)
        {
            await AfterActionAsync();
            if (IsDisposed || Side != side) return;
            if (_linesSide != side) continue;
            var now = _lines.FirstOrDefault(l => l.Kind == field.Kind && Math.Abs(l.ClickX - field.ClickX) <= 2 && Math.Abs(l.ClickY - field.ClickY) <= 2);
            if (A350MfdClear.Said(field, now) is not { } said) continue;
            _announcer.Announce(said);
            return;
        }
        _announcer.Announce(A350MfdClear.NotCleared(field));
    }

    /// <summary>What a pick says when it pressed nothing: the list could not be read, or no longer shows the entry.</summary>
    internal const string ListUnreadSaid = "The MFD's list could not be read: nothing was chosen. Try again.",
        EntryGoneSaid = "The MFD's list has moved: nothing was chosen. Choose again.";

    /// <summary>Picks an entry of an open list, within a run; false when nothing was picked, which is said. A list with all its entries
    /// on screen takes a click. In a longer one [A350-66] a click can pick another entry: the aircraft tries it on every entry, and one
    /// scrolled away keeps the place it was last drawn at (HAYA2R clicked, TOSN2R in the flight plan). There the KCCU's DOWN and UP
    /// bring the box to the entry, and its ENTER picks the boxed one, once two reads in a row show the box on it.</summary>
    private async Task<bool> PickEntryAsync(int side, MfdLine entry)
    {
        bool Said(string words)
        {
            if (!IsDisposed) _announcer.AnnounceImmediate(words);
            return false;
        }
        var cap = await _drawNow(side);
        if (IsDisposed) return false;
        if (cap is not { Ok: true }) return Said(ListUnreadSaid);
        if (A350MfdShapes.ListOfCapture(cap, entry.ClickX) is not { } list || list.Total <= list.Visible)
            return Went(await _input.ActAsync(side, entry.ClickX, entry.ClickY, null));
        string name = A350MfdListSearch.Name(entry);
        if (A350MfdListSearch.Row(A350MfdShapes.ReadCapture(cap), name, entry) is not int row) return Said(EntryGoneSaid);
        int target = list.First + row;
        await _input.MoveCursorAsync(side, "MFD");
        for (int tries = 0; tries < 4; tries++)
        {
            // With no row boxed (the mouse was on the list) one press shows where the box is.
            int? at = list.First + list.Highlight;
            for (int n = at is int from ? Math.Abs(target - from) : 1; n > 0; n--)
            {
                _input.Press(side, at > target ? "UP" : "DOWN");
                await Wait(ListKeyPaceMs);
                if (IsDisposed) return false;
            }
            if (await BoxAtRestAsync(side) is not { } rest) return Said(ListUnreadSaid);
            list = rest.List;
            if (list.First + list.Highlight != target) continue;
            if (!A350MfdListSearch.IsAt(rest.Lines, name, list.Highlight)) return Said(EntryGoneSaid);
            _input.Press(side, "ENTER");
            return true;
        }
        return Said(ListStuckSaid);
    }

    /// <summary>The open list once two reads in a row show its box and its rows in one place; null with no list or none at rest.</summary>
    private async Task<(MfdList List, IReadOnlyList<MfdLine> Lines)?> BoxAtRestAsync(int side)
    {
        MfdList? last = null;
        for (int waited = 0; waited <= ListMovedWithinMs; waited += ListReadPaceMs)
        {
            var now = await ListShownAsync(side);
            if (IsDisposed) return null;
            if (now is { } n && n.List == last) return n;
            last = now?.List;
            await Wait(ListReadPaceMs);
        }
        return null;
    }

    /// <summary>Backspace and Delete on the list, as the A380's MFD window has them (<see cref="A350MfdClear.Decide"/>): the box's text,
    /// then the FMS message (the KCCU's CLR), then the selected field (a click, a BACKSPACE, ESC); Delete the selected field alone.</summary>
    private async Task ClearKeyAsync(bool delete)
    {
        int i = _list.SelectedIndex;
        var selected = i >= 0 && i < _listed.Count ? _listed[i] : null;
        var (action, say) = A350MfdClear.Decide(_scratchpad.Text, MessageShown(_lines), selected, delete);
        // A press waits on an action already running, said aloud, never dropped unheard (as PressPage); the box's own outcomes never wait.
        if (A350MfdClear.NeedsMfd(action))
        {
            if (Refused()) return;
            if (_input.Busy)
            {
                _announcer.AnnounceImmediate("The MFD is still busy with the last entry; press the key again");
                return;
            }
        }
        switch (action)
        {
            case MfdClearAction.ClearScratchpadBox:
                _scratchpad.Clear();
                break;
            case MfdClearAction.ClearMessage:
            case MfdClearAction.KccuClr:
                PressKey("CLR");
                break;
            case MfdClearAction.ClearField:
            case MfdClearAction.ClearNote:
                if (_linesSide != Side)
                {
                    _announcer.AnnounceImmediate("The list was the other side's MFD; reading this side's now");
                    await RefreshAsync(false);
                    return;
                }
                switch (action == MfdClearAction.ClearNote
                    ? await _input.ClearNoteAsync(Side, selected!.ClickX, selected.ClickY, A350MfdClear.NoteOf(selected)!.Length)
                    : await _input.ClearAsync(Side, selected!.ClickX, selected.ClickY))
                {
                    case MfdAction.Busy:
                        return;
                    case var refused and (MfdAction.Unreachable or MfdAction.MouseOff or MfdAction.Dark or MfdAction.NotShown or MfdAction.HeldElsewhere):
                        _announcer.AnnounceImmediate(RefusalSaid(refused));
                        return;
                }
                await SayClearedAsync(Side, selected);
                return;
            case MfdClearAction.Nothing:
                return;
        }
        if (say != null) _announcer.AnnounceImmediate(say);
    }

    /// <summary>Whether the MFD shows an FMS message in its scratchpad (or, on the checklists, in its place): a read with none is an
    /// empty scratchpad, and a torn read or one without its box is no message (<see cref="A350MfdPage.NoMessageRead"/>).</summary>
    internal static bool MessageShown(IReadOnlyList<MfdLine> lines) =>
        A350MfdPage.Scratchpad(lines) is { } pad && pad != "Scratchpad: empty" && !A350MfdPage.NoMessageRead(pad);

    /// <summary>Shows a page as its KCCU page key does (A350Hotkeys.MfdPages: another aircraft's window key opening the
    /// window on the A350's own page). While a line's action runs the key is refused aloud, never dropped unheard (final
    /// review 2026-10-29: the window came forward on the page it was on).</summary>
    internal void PressPage(string key)
    {
        if (Refused()) return;
        if (_input.Busy)
        {
            _announcer.AnnounceImmediate("The MFD is still busy with the last entry; press the key again");
            return;
        }
        PressKey(key);
    }

    /// <summary>The pace of the KCCU's list keys: 350 ms moved a ten-row list to its end in fourteen presses (live 2026-11-03).</summary>
    private const int ListKeyPaceMs = 350;

    /// <summary>PageDown and PageUp (plan 09 Task 4; the owner's answer to question 14): a long list open on the MFD pages a screen at a
    /// time with the KCCU's own DOWN and UP at the measured pace, read again once its draw shows it moved, the selection on its first
    /// new row; at its end "End of list" (its top "Top of list") and nothing sent. With no list open they scroll the page, saying
    /// "Previous page" or "Next page" as the A380's window does (plan 25). A list's paging is one run of presses (<see cref="BeginRun"/>):
    /// a page takes about six seconds, and a second one begun meanwhile skipped rows (review of PR 392).</summary>
    private async Task PageAsync(bool down)
    {
        if (Refused() || _input.Busy) return;
        int side = Side;
        var cap = await _drawNow(side);
        if (IsDisposed) return;
        if (cap is not { Ok: true } || A350MfdShapes.ListOfCapture(cap) is not { } list)
        {
            var page = cap is { Ok: true } ? A350MfdShapes.ReadCapture(cap) : Array.Empty<MfdLine>();
            if (A350MfdPage.PagingKey(page, down) is { } key)
            {
                if (!BeginRun()) return;
                try { await PageByKeyAsync(side, page, key, down); }
                finally { EndRun(); }
                return;
            }
            if (RowsOf(page) is { Count: > 1 } rows)
            {
                if (!BeginRun()) return;
                _paging = true;
                try { await PageFlightPlanAsync(side, rows, down); }
                finally
                {
                    _paging = false;
                    EndRun();
                }
                return;
            }
            if (PressKey(down ? "SCROLL_DOWN" : "SCROLL_UP", side)) _announcer.Announce(down ? "Next page" : "Previous page");
            return;
        }
        if ((down ? A350MfdPage.PageDownPresses(list) : A350MfdPage.PageUpPresses(list)) is not int presses)
        {
            _announcer.AnnounceImmediate(down ? "End of list" : "Top of list");
            return;
        }
        if (!BeginRun()) return;
        try { await PageListAsync(side, list, down, presses); }
        finally { EndRun(); }
    }

    /// <summary>Pages by the page's own key (D-ATIS/RECEIVED's, WIND's waypoints): the KCCU's wheel does nothing there, and "Next page" was said
    /// all the same (live 2026-12-25). The selection goes to the first row that is new. A grey key, or a page that stays as it was, is
    /// the end.</summary>
    private async Task PageByKeyAsync(int side, IReadOnlyList<MfdLine> page, MfdLine key, bool down)
    {
        if (!key.Spoken.EndsWith(", grey", StringComparison.Ordinal))
        {
            if (!Went(await _input.ActAsync(side, key.ClickX, key.ClickY, null), "")) return;
            for (int read = 0; read < 3; read++)
            {
                await AfterActionAsync();
                if (IsDisposed || Side != side) return;
                // The window's own lines, where the display is drawn and the crash window's, are no part of the page.
                var after = _lines.Where(l => !IsWhereLine(l) && !IsCrashLine(l)).ToList();
                if (_linesSide != side || A350MfdPage.SteppedTo(page, after) is not { } now) continue;
                _announcer.Announce(down ? "Next page" : "Previous page");
                int first = _lines.ToList().FindIndex(l => l.Spoken == now[0].Spoken);
                if (ListedIndex(_lines, first) is int row && row < _list.Items.Count) _list.SelectedIndex = row;
                return;
            }
        }
        _announcer.Announce(down ? "End of list" : "Top of list");
    }

    /// <summary>The pace of the wheel's steps on an F-PLN, and how long the display has to show them: eight steps 150 ms apart moved it
    /// eight rows (live 2026-12-25).</summary>
    private const int WheelPaceMs = 150, FlightPlanMovedWithinMs = 2100;

    /// <summary>An F-PLN is being turned a page: the rows passing under the selection were read out before "Next page".</summary>
    private bool _paging;

    /// <summary>Whether the window follows the MFD once a second now: not while something is typed, searched or paged.</summary>
    internal bool RefreshesBySecond => !Entering && !_searching && !_paging;

    private static IReadOnlyList<string> RowsOf(IReadOnlyList<MfdLine> lines) =>
        A350MfdPage.FlightPlanRows(lines).Select(i => lines[i].Spoken).ToList();

    /// <summary>An F-PLN paged as a list is: the wheel moves it a row a step, which said "Next page" and brought one more waypoint. The
    /// last row shown becomes the first, and the selection goes to the first new one; going up, to the top row. At an end the plan
    /// stands still (its wheel does nothing there): "End of list", "Top of list".</summary>
    private async Task PageFlightPlanAsync(int side, IReadOnlyList<string> rows, bool down)
    {
        IReadOnlyList<string>? now = null;
        // Room left under the last row: all of the plan's end is on the page.
        if (!down || rows.Count >= A350MfdPage.FlightPlanRowsShown)
        {
            for (int i = 0; i < A350MfdPage.FlightPlanRowsShown - 1; i++)
            {
                _input.Press(side, down ? "SCROLL_DOWN" : "SCROLL_UP");
                await Wait(WheelPaceMs);
                if (IsDisposed) return;
            }
            IReadOnlyList<string>? last = null;
            for (int waited = 0; now == null && waited <= FlightPlanMovedWithinMs; waited += ListReadPaceMs)
            {
                await Wait(ListReadPaceMs);
                if (IsDisposed) return;
                if (await _drawNow(side) is not { Ok: true } cap) continue;
                var read = RowsOf(A350MfdShapes.ReadCapture(cap));
                if (read.Count > 0 && !A350MfdPage.SameRows(read, rows) && last != null && A350MfdPage.SameRows(read, last)) now = read;
                last = read;
            }
        }
        if (IsDisposed) return;
        if (now == null)
        {
            _announcer.AnnounceImmediate(down ? "End of list" : "Top of list");
            return;
        }
        _announcer.Announce(down ? "Next page" : "Previous page");
        await RefreshAsync(true);
        if (IsDisposed) return;
        var places = A350MfdPage.FlightPlanRows(_lines);
        int first = down ? A350MfdPage.RowsKept(rows, now) : 0;
        if (places.Count > 0 && ListedIndex(_lines, places[Math.Min(first, places.Count - 1)]) is int row && row < _list.Items.Count)
            _list.SelectedIndex = row;
    }

    /// <summary>The keys that page the list, then the window's list once the draw shows it moved; no key more once the window is closed.</summary>
    private async Task PageListAsync(int side, MfdList list, bool down, int presses)
    {
        int first = down ? Math.Min(list.First + list.Visible, list.Total - list.Visible) : Math.Max(list.First - list.Visible, 0);
        var paged = await MoveListAsync(side, list, first, presses);
        if (IsDisposed) return;
        await RefreshAsync(true);
        if (paged is not { List: var moved }) return;
        // The first new row: under the rows kept going down, the top row going up.
        int scrolled = Math.Abs(moved.First - list.First);
        int row = down ? Math.Max(0, moved.Visible - scrolled) : 0;
        var items = _listed.Select((l, i) => (l, i)).Where(p => p.l.Kind == "menuitem").ToList();
        if (row < items.Count && items[row].i < _list.Items.Count) _list.SelectedIndex = items[row].i;
    }

    /// <summary>How often the display is read after a list's keys, and for how long at most: a busy one answers late.</summary>
    private const int ListReadPaceMs = 300, ListMovedWithinMs = 5000;

    /// <summary>The list open on a fresh draw of the side's MFD, with the page's lines of that draw; null with none.</summary>
    private async Task<(MfdList List, IReadOnlyList<MfdLine> Lines)?> ListShownAsync(int side) =>
        await _drawNow(side) is { Ok: true } cap && A350MfdShapes.ListOfCapture(cap) is { } list ? (list, A350MfdShapes.ReadCapture(cap)) : null;

    /// <summary>Presses the KCCU's DOWN or UP until the list's row <paramref name="first"/> is its top one, and gives the list as it then
    /// stands: there, or where two reads in a row find it at rest (a key was not taken), never in the middle of its way. Null when it
    /// did not move, the window closed or the pilot stopped the search.</summary>
    private async Task<(MfdList List, IReadOnlyList<MfdLine> Lines)?> MoveListAsync(int side, MfdList list, int first, int presses)
    {
        for (int i = 0; i < presses; i++)
        {
            _input.Press(side, first > list.First ? "DOWN" : "UP");   // the side it read, even if the Side box changed since
            await Wait(ListKeyPaceMs);
            if (IsDisposed || _searchStopped) return null;
        }
        (MfdList List, IReadOnlyList<MfdLine> Lines)? last = null;
        for (int waited = 0; waited <= ListMovedWithinMs; waited += ListReadPaceMs)
        {
            if (await ListShownAsync(side) is { } now && A350MfdPage.ListMoved(list, now.List))
            {
                if (now.List.First == first || last?.List == now.List) return now;
                last = now;
            }
            await Wait(ListReadPaceMs);
            if (IsDisposed || _searchStopped) return null;
        }
        return last;
    }

    /// <summary>The word being typed at an open list [A350-61], when its last letter came, that letter's number, and whether no entry on
    /// screen has it.</summary>
    private string _word = "";
    private long _wordAt;
    private int _letters;
    private bool _wordUnfound;

    /// <summary>A search through the open list goes on; a key stops it.</summary>
    private bool _searching, _searchStopped;

    /// <summary>A letter or digit typed while a list is open on the MFD: the entry on screen the word so far names, among the list's
    /// alone. With none there the rest of the list is searched once the pilot stops typing: T of TOSN alone would page it at once.</summary>
    private void TypeInList(char typed)
    {
        if (_running)
        {
            Refused();   // the list is on its way
            return;
        }
        long now = Environment.TickCount64;
        bool goesOn = _word.Length > 0 && now - _wordAt < A350MfdListSearch.PauseMs;
        (_word, _wordAt) = ((goesOn ? _word : "") + char.ToUpperInvariant(typed), now);
        int letter = ++_letters, on = _list.SelectedIndex;
        int? row = A350MfdListSearch.Find(_listed, on, _word, next: _word.Length == 1);
        if (row == null && A350MfdListSearch.IsOneLetter(_word) && A350MfdListSearch.Find(_listed, on, _word[..1], next: true) is int again)
            (row, _word) = (again, _word[..1]);
        _wordUnfound = row == null;
        if (row is int found && found < _list.Items.Count) _list.SelectedIndex = found;
        else if (_wordUnfound) _ = SearchOnceTypedAsync(letter);
    }

    private async Task SearchOnceTypedAsync(int letter)
    {
        await Wait(A350MfdListSearch.PauseMs);
        if (!IsDisposed && letter == _letters && _wordUnfound) await SearchListAsync();
    }

    /// <summary>Ends the word being typed: a pause still running for it searches for nothing.</summary>
    private void EndWord() => (_word, _wordUnfound, _letters) = ("", false, _letters + 1);

    /// <summary>What a search through the list ended with, when not with the entry.</summary>
    internal const string SearchStoppedSaid = "Search stopped", ListClosedSaid = "The list has closed", ListStuckSaid = "The MFD's list did not move";

    /// <summary>Looks for the typed word in the open list past the rows on screen, paging it as Page Down does, and lands on the entry;
    /// with none, the list goes back to where it stood and the pilot is told. One run of presses [A350-54]; any key stops it.</summary>
    private async Task SearchListAsync()
    {
        string word = _word;
        int side = Side;
        EndWord();
        if (word.Length == 0 || _linesSide != side || !A350MfdListSearch.IsOpen(_listed) || Refused()) return;
        if (!BeginRun())
        {
            _announcer.AnnounceImmediate(StillBusy);
            return;
        }
        (_searching, _searchStopped) = (true, false);
        string? ended = null;
        try { ended = await PageToWordAsync(side, word); }
        catch (Exception ex)
        {
            // Best-effort, as a refresh is: a failed read ends the search, never the window.
            ended = ListStuckSaid;
            if (_refreshFailures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "MFD window list search: " + ex);
        }
        finally
        {
            (_searching, _searchStopped) = (false, false);
            EndRun();
        }
        // A torn draw leaves the window's rows as they were: read again until they hold the entry.
        for (int tries = 0; tries < 5 && !IsDisposed; tries++)
        {
            await RefreshAsync(true);
            if (IsDisposed) return;
            if (ended != null)
            {
                _announcer.AnnounceImmediate(ended);
                return;
            }
            if (A350MfdListSearch.Find(_listed, -1, word) is int found && found < _list.Items.Count)
            {
                _list.SelectedIndex = found;
                return;
            }
            await Wait(ListReadPaceMs);
        }
    }

    /// <summary>Pages the open list until an entry on screen has the word (null), else what to say (<see cref="SearchListAsync"/>).</summary>
    private async Task<string?> PageToWordAsync(int side, string word)
    {
        if (await ListShownAsync(side) is not { } shown) return ListClosedSaid;
        int began = shown.List.First;
        bool up = false, told = false;
        // Every step moves the list, so its rows down and up again are more steps than any search takes.
        for (int step = 0; step <= 2 * shown.List.Total; step++)
        {
            if (A350MfdListSearch.Find(shown.Lines, -1, word) != null) return null;
            if (A350MfdListSearch.NextFirst(shown.List, began, ref up) is not int next) break;
            if (!told) _announcer.Announce("Searching for " + word);   // a screen takes some six seconds
            told = true;
            if (await MoveListAsync(side, shown.List, next, A350MfdPage.PressesTo(shown.List, next)) is not { } moved)
                return await NotMovedAsync(side);
            shown = moved;
        }
        if (shown.List.First != began
            && await MoveListAsync(side, shown.List, began, A350MfdPage.PressesTo(shown.List, began)) == null && _searchStopped)
            return SearchStoppedSaid;
        return word + " is not in the list";
    }

    private async Task<string> NotMovedAsync(int side) =>
        _searchStopped ? SearchStoppedSaid : IsDisposed || await ListShownAsync(side) != null ? ListStuckSaid : ListClosedSaid;

    /// <summary>What Alt+N says once the display shows what the key did (<see cref="NotepadKeyAsync"/>).</summary>
    internal const string NotepadOpenSaid = "Notepad open", NotepadClosedSaid = "Notepad closed";

    /// <summary>The KCCU's NOTEPAD key.</summary>
    private const string NotepadKey = "NOTEPAD";

    /// <summary>How often the display is read after the NOTEPAD key, and for how long: it showed the key within 0.7 s (live
    /// 2026-12-22, the first officer's MFD on the ground). <see cref="NotepadSettledMs"/> is the wait of every other key
    /// (<see cref="AfterActionAsync"/>): with no read from before the key, a read counts from then on.</summary>
    private const int NotepadReadPaceMs = 300, NotepadWithinMs = 2100, NotepadSettledMs = 600;

    /// <summary>The NOTEPAD presses so far: only the last one's read-back is said.</summary>
    private int _notepadPresses;

    /// <summary>Alt+N, the KCCU's NOTEPAD key. The one key opens the notepad over the scratchpad's row and closes it, and nothing
    /// said which of the two a press did: a slip of the key left it open, and what was typed next went into it (the owner's
    /// landing at KMIA, 2026-12-21: a BTV exit distance). After the key the window says the state the display shows (the owner,
    /// 2026-12-22: "Yes, say it"), never the one the key should have made: the page is read before the key, then until it shows
    /// the other state, and the last read is said, also when the aircraft did not take the key. With no read from before the key
    /// (a torn reading) the first read after a key's usual wait is taken. A screen that reads as no page (dark, no draw) says
    /// nothing. Of presses in a row only the last speaks, for the state they left. One state read back after the press, which
    /// no screen reader says [CORE-7].</summary>
    private async Task NotepadKeyAsync()
    {
        if (Refused() || _input.Busy) return;
        int side = Side, press = ++_notepadPresses;
        try
        {
            bool? before = await NotepadShownAsync(side);
            if (IsDisposed || Refused() || _input.Busy) return;
            _input.Press(side, NotepadKey);
            bool? now = null;
            for (int waited = NotepadReadPaceMs; waited <= NotepadWithinMs; waited += NotepadReadPaceMs)
            {
                await Wait(NotepadReadPaceMs);
                if (IsDisposed) return;
                if (await NotepadShownAsync(side) is not bool read || before == null && waited < NotepadSettledMs) continue;
                now = read;
                if (now != before) break;
            }
            if (IsDisposed) return;
            if (press == _notepadPresses && now is bool open) _announcer.Announce(open ? NotepadOpenSaid : NotepadClosedSaid);
        }
        catch (Exception ex)
        {
            // Best-effort, as a refresh is: the key is the pilot's, its read-back never takes the window down.
            if (_refreshFailures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "MFD window notepad key: " + ex);
        }
        await RefreshAsync(true);
    }

    /// <summary>Whether a fresh draw of the side's MFD shows the notepad open; null when the screen is dark, the draw failed or
    /// it reads as no page.</summary>
    private async Task<bool?> NotepadShownAsync(int side) =>
        !_isDark(side) && await _drawNow(side) is { Ok: true } cap ? A350MfdPage.NotepadOpen(A350MfdShapes.ReadCapture(cap)) : null;

    /// <summary>Presses a KCCU key of <paramref name="side"/> (the Side box's when not given), unless a line's action is running: its
    /// keys would land among the action's. During a run, or while another window has the KCCU, it says so (<see cref="Refused"/>).
    /// True when it was pressed.</summary>
    private bool PressKey(string key, int? side = null)
    {
        if (Refused() || _input.Busy) return false;
        _input.Press(side ?? Side, key);
        _ = AfterActionAsync();
        return true;
    }

    /// <summary>What an Alt key of the window does, for the key itself and for the button that shows it, so a button does exactly
    /// what its key does: one press of a KCCU key the cockpit has, and nothing else [A350-28]. Alt+Shift+F presses SEC
    /// (<see cref="ShiftPageKeys"/>), any other letter its KCCU key (<see cref="PageKeys"/>; MAILBOX also opens the mailbox
    /// window, where the cursor then is; NOTEPAD's press is followed by what the display shows of it,
    /// <see cref="NotepadKeyAsync"/>). False for any other key.</summary>
    private bool PressHotkey(Keys keyData)
    {
        if ((keyData & Keys.Alt) != Keys.Alt) return false;
        var key = keyData & Keys.KeyCode;
        if ((keyData & Keys.Shift) == Keys.Shift && ShiftPageKeys.TryGetValue(key, out var shifted))
        {
            PressKey(shifted);
            return true;
        }
        if (PageKeys.TryGetValue(key, out var page))
        {
            // NOTEPAD is the one key that changes no page: what it did is said (NotepadKeyAsync).
            if (page == NotepadKey) _ = NotepadKeyAsync();
            else PressKey(page);
            if (page == "MAILBOX") _openMailbox?.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>Bit 30 of a key message's lParam: the key was down before it, so the message is a held key's repeat.</summary>
    private const long KeyWasDownBit = 1L << 30;

    /// <summary>The letter or digit a key types: the digit row's with Shift or without, as a French keyboard has its digits on Shift.</summary>
    private static char? LetterOf(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        >= Keys.A and <= Keys.Z and var letter => (char)letter,
        >= Keys.D0 and <= Keys.D9 and var digit => (char)digit,
        >= Keys.NumPad0 and <= Keys.NumPad9 and var pad => (char)('0' + (pad - Keys.NumPad0)),
        _ => null,
    };

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        // A modifier alone (Control hushes the screen reader) neither stops a search nor ends a word.
        bool modifier = key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin;
        if (_searching && !modifier)
        {
            // Any key stops the search, and only that; a key still held down from before it (the Enter that began it) is no new press.
            if (((long)msg.LParam & KeyWasDownBit) == 0) _searchStopped = true;
            return true;
        }
        if (ActiveControl == _list && A350MfdListSearch.IsOpen(_listed) && !modifier)
        {
            // Taken here, as a key: no letter reaches the list box, whose own way with letters goes over every row of the page.
            if (LetterOf(keyData) is char typed)
            {
                TypeInList(typed);
                return true;
            }
            // Enter right after a word not on screen would press the entry the pilot has not left yet: it searches for the word.
            if (keyData == Keys.Enter && _wordUnfound)
            {
                _ = SearchListAsync();
                return true;
            }
            EndWord();
        }
        // Alt+S: the scratchpad box (the A380 MFD window's key).
        if (keyData == (Keys.Alt | Keys.S))
        {
            _scratchpad.Focus();
            return true;
        }
        if (PressHotkey(keyData)) return true;
        if (ActiveControl == _list)
        {
            if (ArrowKeys.TryGetValue(keyData, out var arrow))
            {
                PressKey(arrow);
                return true;
            }
            switch (keyData)
            {
                case Keys.Enter: _ = ActivateAsync(); return true;
                case Keys.Back: _ = ClearKeyAsync(delete: false); return true;
                case Keys.Delete: _ = ClearKeyAsync(delete: true); return true;
                case Keys.PageUp: _ = PageAsync(down: false); return true;
                case Keys.PageDown: _ = PageAsync(down: true); return true;
            }
        }
        if (keyData == Keys.F5) { _ = RefreshAsync(true); return true; }
        if (keyData == Keys.Escape)
        {
            // In the scratchpad box with text, Escape empties it (the A380 window's); else it closes the window.
            if (ActiveControl == _scratchpad && _scratchpad.Text.Length > 0)
            {
                _scratchpad.Clear();
                _announcer.AnnounceImmediate("Scratchpad cleared");
                return true;
            }
            // Escape closes unless a drop-down list is open: it closes that list first.
            if (A350DisplayWindow.EscapeCloses(ActiveControl is ComboBox { DroppedDown: true }))
            {
                Close();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>The foreground goes back to the window that had it as this one opened, whatever closed it (a cancelled close keeps it).</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && _previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer?.Stop();
        _timer?.Dispose();
        _timer = null;
        _goToTimer?.Stop();
        _goToTimer?.Dispose();
        _goToTimer = null;
        _closed?.Invoke(_messages.Captain);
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
