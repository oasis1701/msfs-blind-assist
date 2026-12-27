using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The A350 Radio Management Panels as a window (Ctrl+Shift+R, input mode; the A380 window's keys). The list is the
/// chosen RMP's screen (A350GroundDisplays.ReadRmp), refreshed twice a second. Ctrl+1/2/3 picks the radio line; digits
/// and the point are keyed into the cockpit RMP's keypad as you type (the leading 1 and the point are optional: 2 1 9 is
/// 121.900), the first one after selecting that line on the RMP as the manual does (<see cref="A350RmpEntry"/>: the RMP
/// types into its selected line, and its screen shows neither); Backspace deletes the last one (CLR) and says what is
/// left. Enter loads the entry as the line's standby (its line select key) and reads the line back, saying when the RMP
/// refused it; Alt+1/2/3 swaps that line's standby in (the activation key) and reads it back. Alt+V/H/L/N/U press the
/// VHF, HF, TEL, NAV and MENU page keys, and the lines that changed are spoken; Ctrl+Up and Ctrl+Down, Alt+O, Alt+C and Alt+Q
/// press the arrows, LOAD, MSG CLR and the SQWK page the same way (<see cref="ScreenKeys"/>). A key that would leave an entry behind
/// (an activation or page key, another RMP, closing) deletes it first and says so. Alt+T starts a squawk: four digits
/// 0-7, set on the fourth through the stock XPNDR_SET (the A350 keeps the transponder and its RMPs in step); Alt+I the
/// transponder IDENT (<see cref="A350Rmp.IdentKeys"/>), saying the RMP's message. On the other
/// pages the list's lines act (<see cref="A350RmpPage"/>): Enter presses the key of a line that has one; on an LS or VOR
/// frequency or course type the value and press Enter (its key, then the digits; the field takes it as they complete). Keys go in
/// order, one at a time, each once the aircraft has taken the one before (<see cref="A350Rmp.TakenAsync"/>): two in one frame are
/// read in the aircraft's own order (live: 4 3 2 1 typed in a burst became 3412).
/// <para>No key has to be remembered (the owner, 2026-11-27): after the list, Tab reaches a Squawk box (four digits, Enter sets it as
/// Alt+T does) and a button for each page key, LOAD, MSG CLR and IDENT (<see cref="ButtonKeys"/>), each doing what the hotkey its
/// underlined letter names does (<see cref="PressHotkey"/>). The last button, STBY RAD NAV (Alt+R), opens the NAV page's LS and VOR
/// pages and shows whether it is on (<see cref="PressStbyRadNav"/>). The RMP's arrows have no button: on the list Page Up and Page Down press
/// them, as in the MFD window; Ctrl+Up and Ctrl+Down still do.</para>
/// </summary>
public sealed class A350RmpWindow : Form
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>How long after a line select or activation key its line is read back.</summary>
    private const int ReadBackMs = 300;

    /// <summary>After a page key, an arrow, LOAD or MSG CLR: how often the RMP's screen is drawn until it differs from the screen
    /// before the key, and how long it may stay the same before the read-back says "screen unchanged" (sim check 2026-11-26: one
    /// read taken 300 ms after the key said "SQWK page: screen unchanged" while the page then showed).</summary>
    internal const int ChangePollMs = 150, ChangeWaitMs = 1500;

    /// <summary>How often the transponder is looked at after a squawk was sent, and how long it may take to show it: its variable is
    /// streamed about once a second.</summary>
    internal const int SquawkPollMs = 150, SquawkWaitMs = 3000;

    /// <summary>The window's clock in milliseconds and its waits; tests replace both.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<long> Clock { get; init; } = () => Environment.TickCount64;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, Task> Delay { get; init; } = Task.Delay;

    /// <summary>Alt+letter page keys (the A380's V for VHF; T is the squawk, as on the A380).</summary>
    internal static readonly IReadOnlyDictionary<Keys, string> PageKeys = new Dictionary<Keys, string>
    {
        [Keys.V] = "VHF", [Keys.H] = "HF", [Keys.L] = "TEL", [Keys.N] = "NAV", [Keys.U] = "MENU",
    };

    /// <summary>The keys the RMP panels lost to this window: the arrows (Ctrl+Up, Ctrl+Down), LOAD (Alt+O), MSG CLR (Alt+C) and
    /// the SQWK page (Alt+Q), each as the input event names it, with the name its read-back says and whether it is a page key
    /// ("SQWK page: screen unchanged", "LOAD: screen unchanged"). Handled as a page key is.</summary>
    internal static readonly IReadOnlyDictionary<Keys, (string Key, string Name, bool IsPage)> ScreenKeys = new Dictionary<Keys, (string, string, bool)>
    {
        [Keys.Control | Keys.Up] = ("UP", "Up arrow", false),
        [Keys.Control | Keys.Down] = ("DOWN", "Down arrow", false),
        [Keys.Alt | Keys.O] = ("LOAD", "LOAD", false),
        [Keys.Alt | Keys.C] = ("MSG_CLR", "MSG CLR", false),
        [Keys.Alt | Keys.Q] = ("SQWK", "SQWK", true),
    };

    /// <summary>The window's buttons, in their tab order: the six page keys in the panel's order (<see cref="A350Rmp.Pages"/>), then
    /// LOAD, MSG CLR, IDENT and STBY RAD NAV, each with the hotkey it stands for, whose letter its text underlines (the reader says it as
    /// the button's shortcut). The arrows are no buttons: Page Up and Page Down press them (the owner, 2026-11-27).</summary>
    internal static readonly IReadOnlyList<(string Text, Keys Hotkey)> ButtonKeys = new[]
    {
        ("&VHF", Keys.Alt | Keys.V), ("&HF", Keys.Alt | Keys.H), ("TE&L", Keys.Alt | Keys.L), ("S&QWK", Keys.Alt | Keys.Q),
        ("MEN&U", Keys.Alt | Keys.U), ("&NAV", Keys.Alt | Keys.N), ("L&OAD", Keys.Alt | Keys.O), ("MSG &CLR", Keys.Alt | Keys.C),
        ("&IDENT", Keys.Alt | Keys.I), (StbyRadNavText, Keys.Alt | Keys.R),
    };

    /// <summary>The STBY RAD NAV button's text, before its state; R as RAD NAV has in the MFD window.</summary>
    private const string StbyRadNavText = "STBY &RAD NAV";

    private const string StbyRadNavName = "STBY RAD NAV";

    /// <summary>What the Squawk box says to an entry that is no squawk.</summary>
    internal const string NoSquawk = "A squawk is four digits, 0 to 7.";

    /// <summary>What a digit says where no radio and no typed field is there to take it.</summary>
    internal const string NoNumberHere = "Nothing here takes a number";

    private readonly Func<int, A350DrawCapture?> _latest;
    private readonly Func<int, Task<A350DrawCapture?>> _drawNow;
    private readonly Func<int, bool> _isDark;
    private readonly Action<string> _send;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly DisplayListBox _list;
    private readonly ComboBox _side;
    private readonly TextBox _squawkBox;
    private readonly List<Button> _keyButtons = new();
    private IntPtr _previousWindow;
    private readonly A350RmpEntry _entry = new();
    private readonly A350ShownCapture _shown = new();

    /// <summary>Keys to press and read-backs to speak, in order; one pump runs them on the UI thread, after the window
    /// closes too (its entry's deletion).</summary>
    private readonly Queue<Func<Task>> _work = new();
    private bool _pumping;
    private readonly HashSet<string> _failures = new();
    private int _rmp = 1;   // the RMP shown, kept so a change of RMP deletes the entry typed on the one left
    private IReadOnlyList<string> _lines = Array.Empty<string>();
    private readonly Func<string?> _crash, _refused;
    private readonly Func<bool> _canWrite;
    private readonly Func<int?> _squawkNow;
    private readonly Func<int, double?> _radioMode;
    private readonly Func<int, string, Task<bool?>>? _keyTaken;
    private IReadOnlyList<RmpLine> _page = Array.Empty<RmpLine>();
    private readonly System.Text.StringBuilder _tuning = new();   // what is typed for an LS or VOR field, sent on Enter
    private (int Rmp, string Field)? _tuningFor;   // the field it is typed for (FieldNow), null with nothing typed

    // For the tests, which drive the window as a pilot does.
    internal ComboBox SideBox => _side;

    /// <summary>The Squawk box and the buttons (<see cref="ButtonKeys"/>), in their order.</summary>
    internal TextBox SquawkBox => _squawkBox;
    internal IReadOnlyList<Button> KeyButtons => _keyButtons;
    internal IReadOnlyList<string> ShownLines => _lines;
    private System.Windows.Forms.Timer? _timer;
    private bool _busy;
    private int _line = 1;
    private string? _squawk;   // the squawk being typed, or null

    /// <summary>A squawk the window set (BCO16), as it sends it: the window says it.</summary>
    public event Action<int>? SquawkSet;

    /// <summary>A VHF line (1 to 3) the window loads or swaps, told of with each of its keys and as they are through: the window reads the
    /// line back itself, so the frequency call-outs leave it.</summary>
    public event Action<int>? VhfTuned;

    /// <summary>The tuned line's read-back is over: whether it was said. Not with the window closed, its Side box moved or the RMP undrawn
    /// meanwhile, nor after a key not taken: the call-outs then say what they left to it.</summary>
    public event Action<int, bool>? VhfReadBack;

    /// <summary>Presses the keys that load or swap line <paramref name="line"/> and reads it back, telling of a VHF line with each key as it
    /// goes and is asked for: the keys, each waiting for the last and behind those typed before, may outlast one echo window.</summary>
    private void PressTuning(int line, IEnumerable<string> keys, Func<Task<bool>> readBack)
    {
        if (_lines.ElementAtOrDefault(line - 1)?.StartsWith("VHF", StringComparison.Ordinal) != true)
        {
            Press(keys, readBack);
            return;
        }
        void Tell() => VhfTuned?.Invoke(line);
        Press(Rmp, keys, async () =>
        {
            Tell();
            bool said = false;
            try { said = await readBack(); }
            finally { VhfReadBack?.Invoke(line, said); }
        }, Tell, notTaken: () => VhfReadBack?.Invoke(line, false));
    }

    /// <param name="isDark">Whether RMP n's screen is dark (1 to 3).</param>
    /// <param name="crash">The aircraft's crash window's sentence while it shows (<see cref="A350DisplayFeed.Crash"/>): ahead of the rest.</param>
    /// <param name="refused">The display reader's refusal while it refuses the installed A350 (<see cref="A350DisplayFeed.Refused"/>):
    /// said in place of "not available yet".</param>
    /// <param name="canWrite">Whether a write can reach the aircraft: without it a squawk is refused, never said as set.</param>
    /// <param name="squawkNow">The transponder's code (BCO16) as last read, null while unread: a squawk is said as set once it shows it.</param>
    /// <param name="radioMode">RMP n's (1 to 3) STBY RAD NAV variable as last read (<see cref="A350Rmp.RadioModeVar"/>), null while unread.</param>
    /// <param name="keyTaken">Whether the aircraft has taken RMP n's key, null when it cannot be told; without it the keys go at a fixed pace.</param>
    public A350RmpWindow(Func<int, A350DrawCapture?> latest, Func<int, Task<A350DrawCapture?>> drawNow, Func<int, bool> isDark,
        Action<string> send, ScreenReaderAnnouncer announcer, Func<string?>? crash = null, Func<string?>? refused = null,
        Func<bool>? canWrite = null, Func<int?>? squawkNow = null, Func<int, double?>? radioMode = null,
        Func<int, string, Task<bool?>>? keyTaken = null)
    {
        _keyTaken = keyTaken;
        _crash = crash ?? (() => null);
        _refused = refused ?? (() => null);
        _canWrite = canWrite ?? (() => true);
        _squawkNow = squawkNow ?? (() => null);
        _radioMode = radioMode ?? (_ => null);
        _latest = latest;
        _drawNow = drawNow;
        _isDark = isDark;
        _send = send;
        _announcer = announcer;

        Text = "A350 RMP";
        Size = new Size(760, 420);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _side = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Side", TabIndex = 0 };
        _side.Items.AddRange(SideNames);
        _side.SelectedIndex = 0;
        _side.SelectedIndexChanged += (s, e) =>
        {
            Press(_rmp, Abandoned());
            _asked = null;   // asked of the RMP left
            _rmp = Rmp;
            ShowStbyRadNav();
            _ = RefreshAsync(false);
        };

        _list = new DisplayListBox
        {
            Dock = DockStyle.Fill, Font = new Font("Consolas", 11), TabIndex = 1, AccessibleName = "RMP screen",
            AccessibleDescription = ListDescription,
            SuppressTypeAhead = true,   // character keys are RADIO INPUT here, not list navigation (as the A380's RMP window)
        };
        _list.SetText("Loading the RMP...");

        // After the list in the tab order, as the MFD window's scratchpad and page buttons follow its list.
        _squawkBox = new TextBox
        {
            Dock = DockStyle.Bottom, TabIndex = 2, MaxLength = 4, AccessibleName = "Squawk",
            AccessibleDescription = "Type four digits, 0 to 7, then Enter.",
        };
        _squawkBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            _squawk = null;   // an Alt+T entry left half typed is not finished by a later digit
            if (!SetSquawk(_squawkBox.Text.Trim())) _announcer.AnnounceImmediate(NoSquawk);
        };
        var keyButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 3, WrapContents = true };
        foreach (var (text, hotkey) in ButtonKeys)
        {
            // Its text alone names it (an accessible name would hide the underlined letter from the reader).
            var button = new Button { Text = text, AutoSize = true, TabIndex = keyButtons.Controls.Count };
            button.Click += (s, e) => PressHotkey(hotkey);
            keyButtons.Controls.Add(button);
            _keyButtons.Add(button);
        }

        ShowStbyRadNav();

        Controls.Add(_list);
        Controls.Add(_squawkBox);
        Controls.Add(keyButtons);
        Controls.Add(_side);

        // The first control focused as the window is shown: a Focus() in Load runs before the window is visible and does nothing,
        // so focus fell to the first in the tab order, the RMP box. The tab order itself is unchanged.
        ActiveControl = _list;

        Load += async (s, e) =>
        {
            await RefreshAsync(false);
            _timer = new System.Windows.Forms.Timer { Interval = 500 };
            _timer.Tick += async (s2, e2) => await RefreshAsync(false);
            _timer.Start();
        };
    }

    /// <summary>The list's keys, said as it takes focus: what Tab reaches first, then the keys that have no control.</summary>
    internal const string ListDescription = "Tab reaches a Squawk box and a button for each page key, LOAD, MSG CLR, IDENT and STBY RAD NAV. "
        + "Page Up and Page Down press the arrows. Control plus 1 to 3 picks the radio, type a frequency, Enter loads it as standby, "
        + "Alt plus 1 to 3 swaps it in, Backspace deletes a digit. Alt plus T, then four digits: squawk. "
        + "On the other pages Enter presses the line; on a frequency or course, type it, then Enter.";

    /// <summary>The list that shows the chosen RMP's screen.</summary>
    internal DisplayListBox DisplayList => _list;

    /// <summary>Shows the window, or brings the open one forward, with focus on the list, as the other display windows do.</summary>
    public void ShowForm() => _previousWindow = A350WindowOpening.Show(this, _previousWindow, _list);

    private int Rmp => (_side.SelectedIndex < 0 ? 0 : _side.SelectedIndex) + 1;

    /// <summary>A refresh asked for while one runs (F5, another RMP picked mid-draw), run once that one ends: dropped, the
    /// list stayed on the screen it had (cleanup review 2026-10-30; the MFD window's fix of 2026-10-29).</summary>
    private bool _refreshAgain, _refreshAgainNow;

    private async Task RefreshAsync(bool now)
    {
        if (IsDisposed) return;
        ShowStbyRadNav();
        if (_busy)
        {
            _refreshAgain = true;
            _refreshAgainNow |= now;
            return;
        }
        _busy = true;
        try
        {
            // The RMP picked as it began: another picked mid-draw is read by the refresh that follows (final review
            // 2026-10-30: the old RMP's draw was shown under the new one).
            int rmp = Rmp;
            var cap = now ? await _drawNow(rmp) : null;
            if (rmp != Rmp)
            {
                _refreshAgain = true;
                _refreshAgainNow |= now;
                return;
            }
            if (cap is { Ok: true }) _shown.Fresh(_latest(rmp));
            else
            {
                cap = _latest(rmp);
                if (_shown.Superseded(cap)) return;   // older than the fresh draw shown
            }
            if (IsDisposed) return;
            if (cap == null)
            {
                // No screen shown: nothing of the last page is left to act on (final review I3: Enter on this row pressed the old
                // page's line key, or typed the entry into its field). The reader's refusal while it refuses (I1).
                _page = Array.Empty<RmpLine>();
                _lines = Array.Empty<string>();
                _screenShown = false;
                var rows = ListRows(new[] { _refused() ?? A350DisplayStatus.NotAvailableYet }, _crash());
                _head = rows.Count - 1;
                _list.SetLines(rows);
                return;
            }
            ShowScreen(cap, _isDark(Rmp));
        }
        catch (Exception ex)
        {
            // Best-effort: the last good screen stays; each distinct failure once a window, so a report can name it.
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "RMP window refresh: " + ex);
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

    /// <summary>What the list shows of an RMP's screen: dark while its BRT/OFF knob or its power has it dark, as the
    /// status display reads it.</summary>
    internal static IReadOnlyList<string> Lines(A350DrawCapture cap, bool dark)
    {
        if (dark)
            return new[] { Aircraft.IniBuildsA350Definition.DarkScreen };
        var lines = A350GroundDisplays.ReadRmp(cap);
        return lines.Count == 0 ? new[] { "The RMP screen is off." } : lines;
    }

    /// <summary>Whether the list shows an RMP's lit screen, whose lines Enter acts on: false while it shows the "not available" row, a
    /// dark screen or nothing read yet (final review I3).</summary>
    private bool _screenShown;

    /// <summary>Shows an RMP's screen from <paramref name="cap"/> and returns its lines: the page's lines Enter acts on with it, none on a
    /// dark screen (every path that shows a draw comes here, a key's read-back too: a page kept from before the screen went dark was
    /// acted on, final review I3).</summary>
    private IReadOnlyList<string> ShowScreen(A350DrawCapture cap, bool dark)
    {
        _page = dark ? Array.Empty<RmpLine>() : A350RmpPage.Read(cap);
        _screenShown = !dark;
        var lines = Lines(cap, dark);
        Show(lines);
        return lines;
    }

    private void Show(IReadOnlyList<string> lines)
    {
        _lines = lines;
        var rows = ListRows(lines, _crash());
        _head = rows.Count - lines.Count;
        _list.SetLines(rows);
    }

    /// <summary>The list's rows for an RMP's lines: the aircraft's crash window's sentence first while it shows ([A350-35]), then the
    /// lines, which keep their numbers (<see cref="PageIndex"/>).</summary>
    internal static IReadOnlyList<string> ListRows(IReadOnlyList<string> lines, string? crash) => A350DisplayRows.Headed(crash, lines);

    private int _head;   // the rows ahead of the RMP's own lines in the list: 1 while the crash sentence heads it

    /// <summary>The RMP's own line the list is on (0 the first), -1 on the crash sentence.</summary>
    private int PageIndex => _list.SelectedIndex < 0 ? -1 : _list.SelectedIndex - _head;

    /// <summary>Queues keys for the chosen RMP, then <paramref name="then"/> once they are sent.</summary>
    private void Press(IEnumerable<string> keys, Func<Task>? then = null) => Press(Rmp, keys, then);

    /// <param name="going">Told as each key goes and each time the aircraft is asked whether it took it.</param>
    /// <param name="notTaken">In place of <paramref name="then"/>, the run ended by a key not taken.</param>
    private void Press(int rmp, IEnumerable<string> keys, Func<Task>? then = null, Action? going = null, Action? notTaken = null)
    {
        int run = _keyRun;
        var ask = going == null || _keyTaken is not { } asked ? _keyTaken : (r, k) => { going(); return asked(r, k); };
        foreach (var key in keys)
            _work.Enqueue(async () =>
            {
                if (run != _keyRun) return;
                going?.Invoke();
                _send(A350Rmp.Press(rmp, key));
                bool? taken = await A350Rmp.TakenAsync(_keysAskable ? ask : null, rmp, key, Delay, _keysAnswered);
                if (taken == null) _keysAskable = false;
                else _keysAnswered = true;
                if (taken == false) KeysNotTaken(A350Rmp.IsEntryKey(key));
            });
        if (then != null)
            _work.Enqueue(() =>
            {
                if (run == _keyRun) return then();
                notTaken?.Invoke();
                return Task.CompletedTask;
            });
        if (!_pumping) _ = PumpAsync();
    }

    /// <summary>The run of keys the queued ones belong to: each typed character is a press of its own, so a key the aircraft did not take
    /// ends every key queued behind it, the line's key too, not its own press's alone (review 2026-12-26: the rest loaded a frequency short
    /// of a digit).</summary>
    private int _keyRun;

    /// <summary>Whether the keys can be asked for; once not, the keys queued go at the fixed pace, and the next run asks again.</summary>
    private bool _keysAskable = true;

    /// <summary>Whether any ask was answered in this window: from then on one without an answer is a simulator standing still.</summary>
    private bool _keysAnswered;

    /// <summary>Ends the run [A350-68]: what was typed is over, so the next character starts a fresh entry and any other key first clears
    /// what the RMP took of it, and it is said, as the digits were echoed; nothing waits any longer for what the unsent keys would have
    /// changed. A page key is no part of an entry (the CLR presses ahead of it were taken): it ends the run alone.</summary>
    private void KeysNotTaken(bool ofAnEntry)
    {
        _keyRun++;
        _keyWait++;
        _asked = null;
        if (ofAnEntry)
        {
            _entry.Break();
            _brokenAt = Clock();
        }
        if (!IsDisposed) _announcer.AnnounceImmediate(ofAnEntry ? A350Rmp.KeysNotTakenSaid : A350Rmp.KeyNotTakenSaid);
    }

    /// <summary>When the entry was ended, or a character typed on after that last came; null once the pilot has paused.</summary>
    private long? _brokenAt;

    /// <summary>The pause that tells a new entry from the rest of the one just ended.</summary>
    internal const int TypingOnMs = 1000;

    /// <summary>A character still of the entry that was just ended, the pilot typing on: it is no new entry's first digit, and its echo
    /// would cut off the sentence that says so.</summary>
    private bool TypingOn()
    {
        if (_brokenAt is not { } at) return false;
        bool on = Clock() - at < TypingOnMs;
        _brokenAt = on ? Clock() : null;
        return on;
    }

    private async Task PumpAsync()
    {
        _pumping = true;
        try
        {
            while (_work.Count > 0)
                await _work.Dequeue()();
        }
        catch (Exception ex)
        {
            // Best-effort: the next key starts a new pump; each distinct failure once a window.
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "RMP window keys: " + ex);
        }
        finally
        {
            _pumping = false;
            _keysAskable = true;
        }
    }

    /// <summary>A tune from a tuning panel or the Surroundings window emptied RMP <paramref name="rmp"/>'s entry with its own CLR
    /// presses (deferred 14): the window's record of what it had typed there is dropped, pressing nothing; an LS or VOR field's
    /// typing and an entry on another RMP stay.</summary>
    internal void EntryClearedOn(int rmp)
    {
        if (rmp == _rmp) _entry.Forget();
    }

    /// <summary>The CLR presses deleting what was typed and not loaded. What ends with it is said aloud, in one sentence each: a squawk
    /// begun with Alt+T ("Squawk cancelled"), an LS or VOR field's digits and the radio's entry ("272 cleared").</summary>
    private IReadOnlyList<string> Abandoned()
    {
        string typed = _entry.Typed;
        var keys = _entry.Abandon();
        string ended = SquawkEnded() + TuningEnded() + (typed.Length > 0 ? Cleared(typed) : "");
        if (ended.Length > 0) _announcer.AnnounceImmediate(ended.TrimEnd(' ', '.'));
        return keys;
    }

    private static string Cleared(string typed) => typed + " cleared. ";

    /// <summary>Ends a squawk begun with Alt+T and not finished; the words that say so, "" with none begun. What the pilot does next is
    /// not the squawk (review of PR 392: a frequency typed after a forgotten Alt+T set the transponder).</summary>
    private string SquawkEnded()
    {
        if (_squawk == null) return "";
        _squawk = null;
        return SquawkCancelled + ". ";
    }

    private const string SquawkCancelled = "Squawk cancelled";

    /// <summary>Drops what was typed for an LS or VOR field; the words that say so, "" with nothing typed.</summary>
    private string TuningEnded()
    {
        string typed = _tuning.ToString();
        _tuning.Clear();
        _tuningFor = null;
        return typed.Length > 0 ? Cleared(typed) : "";
    }

    /// <summary>The LS or VOR field the list is on, by its RMP and its name ("LS course"); null anywhere else, and while another page was
    /// just asked for.</summary>
    private (int Rmp, string Field)? FieldNow =>
        _asked == null && SelectedLine is { Typed: true } line ? (Rmp, line.Spoken.Split(':')[0]) : null;

    /// <summary>What was typed for another field than the one the list is on now, dropped (<see cref="TuningEnded"/>): a course never
    /// starts with the digits of a frequency.</summary>
    private string StaleTuningEnded() => _tuningFor == FieldNow ? "" : TuningEnded();

    /// <summary>Whether a digit goes to a radio: the RMP's screen is lit and its page has a radio on the picked line, or the page just asked
    /// for has. Anywhere else the picked line's key is a key of that page's own.</summary>
    private bool TakesFrequency => _screenShown && (_asked is { } asked
        ? asked.Page == "VHF" || (asked.Page == "HF" && _line <= 2)
        : A350RmpPage.IsRadio(_page, _line));

    /// <summary>The page key pressed last while its page is not shown yet, with its wait's number (<see cref="_keyWait"/>): a digit typed
    /// right after it belongs to the page asked for, not to the one the list still shows.</summary>
    private (string Page, int Wait)? _asked;

    /// <summary>The latest key that reads back (each press takes the next number): a wait for an older one's change ends saying
    /// nothing, so a burst of keys gets one read-back, the last key's.</summary>
    private int _keyWait;

    /// <summary>A key that reads the screen back: it supersedes any wait still running, and the screen it changes is the one shown now.</summary>
    private (int Wait, IReadOnlyList<string> Before) KeyPressed() => (++_keyWait, _lines);

    /// <summary>Queues <paramref name="keys"/> for <paramref name="rmp"/> and, once they are sent, waits for what they change
    /// (<see cref="ChangesAsync"/>) without holding up the keys that follow.</summary>
    private void PressAndWait(int rmp, IEnumerable<string> keys, string name, bool isPage = true)
    {
        var (wait, before) = KeyPressed();
        Press(rmp, keys, () => { _ = ChangesAsync(rmp, name, before, wait, isPage); return Task.CompletedTask; });
    }

    /// <summary>Speaks what a page key changed on <paramref name="rmp"/>, the RMP the key went to (<see cref="A350Rmp.PageReadBack"/>):
    /// the screen is drawn every <see cref="ChangePollMs"/> until it shows a line <paramref name="before"/> (the screen as the key was
    /// pressed) did not, and read back then; "screen unchanged" only once it has not changed for <see cref="ChangeWaitMs"/> (sim check
    /// 2026-11-26). Nothing once another RMP is picked (whole-branch review 2026-11-13: it took the RMP from the side box as it ran, and
    /// read another RMP's screen as what the key changed), a newer key was pressed, or the window closed.</summary>
    private async Task ChangesAsync(int rmp, string name, IReadOnlyList<string> before, int wait, bool isPage = true)
    {
        // Detached from the pump, so its catch is this one (review fix round 1): each distinct failure once a window, as the pump's.
        try
        {
            await WaitForChangeAsync(rmp, name, before, wait, isPage);
        }
        catch (Exception ex)
        {
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "RMP window read-back: " + ex);
        }
        finally
        {
            if (_asked is { } asked && asked.Wait <= wait) _asked = null;   // shown, or never coming: the page read decides again
        }
    }

    private async Task WaitForChangeAsync(int rmp, string name, IReadOnlyList<string> before, int wait, bool isPage)
    {
        bool Stale() => IsDisposed || rmp != Rmp || wait != _keyWait;
        long start = Clock();
        while (true)
        {
            await Delay(ChangePollMs);
            if (Stale()) return;
            var cap = await _drawNow(rmp);
            if (Stale()) return;
            bool waited = Clock() - start >= ChangeWaitMs;
            if (cap is not { Ok: true })
            {
                if (waited) return;   // never read: nothing to say, as before
                continue;
            }
            bool dark = _isDark(rmp);
            var lines = Lines(cap, dark);
            if (!waited && lines.All(before.Contains)) continue;
            _shown.Fresh(_latest(rmp));
            string said = isPage ? A350Rmp.PageReadBack(name, before, lines) : A350Rmp.KeyReadBack(name, before, lines);   // a key that is no page is not called one
            ShowScreen(cap, dark);   // a dark screen keeps no page to act on (final review I3)
            _announcer.Announce(said);
            return;
        }
    }

    /// <summary>Speaks what IDENT put on the RMP, from a fresh draw (<see cref="A350Rmp.IdentReadBack"/>).</summary>
    private async Task IdentAsync(int rmp)
    {
        await Task.Delay(ReadBackMs);
        if (IsDisposed || rmp != Rmp || await _drawNow(rmp) is not { Ok: true } cap || IsDisposed || rmp != Rmp) return;
        _shown.Fresh(_latest(rmp));
        var lines = ShowScreen(cap, _isDark(rmp));
        _announcer.Announce(A350Rmp.IdentReadBack(lines));
    }

    /// <summary>Reads line <paramref name="line"/> of RMP <paramref name="rmp"/> back from a fresh draw, as
    /// <paramref name="say"/> words it: a line select or activation key's result. The line <paramref name="key"/> presses, where the page
    /// has one, is read in its place. True once said.</summary>
    private async Task<bool> ReadBackAsync(int rmp, int line, Func<string, string>? say = null, string? key = null)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            await Task.Delay(ReadBackMs);
            if (IsDisposed || rmp != Rmp) return false;
            if (await _drawNow(rmp) is not { Ok: true } cap || IsDisposed || rmp != Rmp) continue;
            _shown.Fresh(_latest(rmp));
            var lines = ShowScreen(cap, _isDark(rmp));
            // Its own line: on the VOR page the second left-hand key is VOR 2's frequency, which the list has third.
            int own = key == null ? -1 : _page.ToList().FindIndex(l => l.Key == key);
            if (lines.ElementAtOrDefault(own >= 0 ? own : line - 1) is not { } read) return false;
            _announcer.Announce(say == null ? read : say(read));
            return true;
        }
        return false;
    }

    /// <summary>The line the list is on, when the page's lines are what it shows.</summary>
    private RmpLine? SelectedLine => PageIndex >= 0 && PageIndex < _page.Count ? _page[PageIndex] : null;

    /// <summary>Enter on a line that acts: a typed field takes its key and digits, any other line its key; false for a radio page's line,
    /// where Enter loads the entry.</summary>
    private bool ActOnLine()
    {
        if (SelectedLine is not { Key: { } key } line) return false;
        int rmp = Rmp, at = PageIndex;
        string dropped = StaleTuningEnded();
        if (line.Typed)
        {
            string typed = _tuning.ToString();
            TuningEnded();
            if (A350Rmp.TuningKeys(typed, line.IsFrequency) is not { } digits)
            {
                _announcer.AnnounceImmediate(dropped + (line.IsFrequency ? "A frequency is 108.00 to 117.95" : "A course is 0 to 360"));
                return true;
            }
            _keyWait++;   // its own read-back supersedes a wait still running
            Press(new[] { key }.Concat(digits), () => ReadBackAsync(rmp, at + 1));
            return true;
        }
        if (dropped.Length > 0) _announcer.AnnounceImmediate(dropped.TrimEnd(' ', '.'));
        PressAndWait(rmp, new[] { key }, key);
        return true;
    }

    /// <summary>A digit or point typed on the RMP screen: into the squawk, an LS or VOR field, or the picked radio's scratchpad; where
    /// none of them is there, nothing is pressed and it says so (review of PR 392: the entry's line select key is, on another page, that
    /// page's own key). Taken in ProcessCmdKey, it never reaches the screen reader to echo, so the window says it (review 2026-11-04),
    /// as the squawk entry does.</summary>
    internal void TypeCharacter(char ch)
    {
        if (_squawk != null) { TypeSquawk(ch); return; }
        if (FieldNow == null && TypingOn()) return;
        string dropped = StaleTuningEnded();
        string said = ch == '.' ? "point" : ch.ToString();
        if (FieldNow is { } field)
        {
            _tuningFor = field;
            _tuning.Append(ch);
        }
        else if (TakesFrequency) Press(_entry.Type(ch, _line));
        else said = NoNumberHere;
        _announcer.AnnounceImmediate(dropped + said);
    }

    private void TypeSquawk(char c)
    {
        if (c is < '0' or > '7') { _announcer.AnnounceImmediate("A squawk digit is 0 to 7."); return; }
        _squawk += c;
        _announcer.AnnounceImmediate(c.ToString());
        if (_squawk!.Length < 4) return;
        SetSquawk(_squawk);
        _squawk = null;
    }

    /// <summary>Sets a squawk of four digits 0 to 7 through the stock XPNDR_SET, for Alt+T's fourth digit and the Squawk box's Enter
    /// alike, and says it once the transponder shows it (<see cref="ConfirmSquawkAsync"/>); "Squawk unavailable" when no write can reach
    /// the aircraft. False, sending and saying nothing, for anything else.</summary>
    private bool SetSquawk(string code)
    {
        if (A350Rmp.SquawkBcd(code) is not int bcd) return false;
        if (!_canWrite())
        {
            _announcer.AnnounceImmediate("Squawk unavailable");
            return true;
        }
        SquawkSet?.Invoke(bcd);   // said here: the squawk call-out leaves it
        _send($"{bcd} (>K:XPNDR_SET)");
        _ = ConfirmSquawkAsync(code, bcd);
        return true;
    }

    private int _squawkRun;   // the latest squawk sent: an older one's wait ends saying nothing

    /// <summary>Says a squawk that was sent as the transponder has it (review of PR 392: it was said as set whether or not anything had
    /// reached the aircraft): "Squawk 4321" once it reads back, else what the transponder shows instead, after
    /// <see cref="SquawkWaitMs"/>. It goes on after the window closes, as the call-out leaves the code to it.</summary>
    private async Task ConfirmSquawkAsync(string code, int bcd)
    {
        int run = ++_squawkRun;
        try
        {
            for (long start = Clock(); _squawkNow() != bcd; await Delay(SquawkPollMs))
            {
                if (run != _squawkRun) return;
                if (Clock() - start < SquawkWaitMs) continue;
                _announcer.AnnounceImmediate(_squawkNow() is int now
                    ? $"Squawk {code} not set: the transponder shows {now:X4}" : $"Squawk {code} sent, not read back");
                return;
            }
            if (run == _squawkRun) _announcer.AnnounceImmediate($"Squawk {code}");
        }
        catch (Exception ex)
        {
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "RMP window squawk: " + ex);
        }
    }

    /// <summary>Whether STBY RAD NAV is on at RMP <paramref name="rmp"/>, null while its variable is unread.</summary>
    private bool? StbyRadNavOn(int rmp) => _radioMode(rmp) is double mode ? mode > 0.5 : null;

    /// <summary>The state asked for on each RMP and not read back yet (<see cref="PressStbyRadNav"/>), with its press's number: a second
    /// press before the variable's next reading turns that one over, not the reading.</summary>
    private readonly Dictionary<int, (bool On, int Press)> _stbyRadNavAsked = new();
    private int _stbyRadNavPress;

    /// <summary>Puts the picked RMP's state on the STBY RAD NAV button, its bare name while unread; changed only when it differs.</summary>
    private void ShowStbyRadNav()
    {
        string text = StbyRadNavOn(Rmp) is bool on ? $"{StbyRadNavText}: {(on ? "On" : "Off")}" : StbyRadNavText;
        if (_keyButtons[^1].Text != text) _keyButtons[^1].Text = text;
    }

    /// <summary>The RMP's STBY RAD NAV key: turned over, after what was typed and not loaded is deleted as before every other key. Nothing is
    /// sent while its state is unread or no write can reach the aircraft, nor on a dark RMP: its variable takes a write without power too, and
    /// "On" would then be said of an RMP that tunes nothing.</summary>
    private void PressStbyRadNav()
    {
        int rmp = Rmp;
        if (!_canWrite() || (_stbyRadNavAsked.TryGetValue(rmp, out var asked) ? asked.On : StbyRadNavOn(rmp)) is not bool now)
        {
            _announcer.AnnounceImmediate(StbyRadNavName + " unavailable");
            return;
        }
        if (_isDark(rmp))
        {
            _announcer.AnnounceImmediate(StbyRadNavName + " unavailable: the RMP is dark");
            return;
        }
        int press = ++_stbyRadNavPress;
        _stbyRadNavAsked[rmp] = (!now, press);
        Press(rmp, Abandoned());
        _work.Enqueue(async () =>
        {
            _send(A350Rmp.StbyRadNav(rmp, !now));
            _ = ConfirmStbyRadNavAsync(rmp, !now, press);
            await Task.Delay(A350Rmp.KeyGapMs);
        });
        if (!_pumping) _ = PumpAsync();
    }

    /// <summary>Waits for STBY RAD NAV to read as asked, then shows it on the button, and says it unless the focus is on that button, whose
    /// new text the screen reader says ([CORE-7]). Not taken within <see cref="SquawkWaitMs"/> it is said with the state it has. A newer
    /// press on the same RMP or another RMP picked says nothing; with the window closed, only that it is still on.</summary>
    private async Task ConfirmStbyRadNavAsync(int rmp, bool on, int press)
    {
        try
        {
            bool Current() => _stbyRadNavAsked.TryGetValue(rmp, out var asked) && asked.Press == press;
            long start = Clock();
            while (Current() && StbyRadNavOn(rmp) != on && Clock() - start < SquawkWaitMs)
                await Delay(SquawkPollMs);
            if (!Current()) return;
            _stbyRadNavAsked.Remove(rmp);
            if (IsDisposed) { SayStbyRadNavStillOn(rmp); return; }
            if (rmp != Rmp) return;
            ShowStbyRadNav();
            string state = StbyRadNavOn(rmp) is bool now ? now ? "On" : "Off" : "not read";
            if (StbyRadNavOn(rmp) != on) _announcer.AnnounceImmediate($"{StbyRadNavName} not changed: {state}");
            else if (ActiveControl != _keyButtons[^1]) _announcer.AnnounceImmediate($"{StbyRadNavName}: {state}");
        }
        catch (Exception ex)
        {
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "RMP window STBY RAD NAV: " + ex);
        }
    }

    /// <summary>The RMPs as the Side box names them, RMP 1 first.</summary>
    private static readonly string[] SideNames = { "Captain", "First officer", "RMP 3" };

    /// <summary>Says once, as the window closes, at which of <paramref name="rmps"/> STBY RAD NAV is still on: the FMS then tunes no navaid,
    /// and nothing outside this window shows it. A key pressed and not read back yet is left to its own wait
    /// (<see cref="ConfirmStbyRadNavAsync"/>), and nothing is said of an aircraft that is gone.</summary>
    private void SayStbyRadNavStillOn(params int[] rmps)
    {
        if (!_canWrite()) return;
        var on = rmps.Where(rmp => !_stbyRadNavAsked.ContainsKey(rmp) && StbyRadNavOn(rmp) == true).Select(rmp => SideNames[rmp - 1]).ToList();
        if (on.Count > 0) _announcer.Announce($"{StbyRadNavName} still on: {string.Join(", ", on)}");
    }

    /// <summary>The digit or point a key types, or null.</summary>
    private static char? Typed(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => (char)('0' + (key - Keys.D0)),
        >= Keys.NumPad0 and <= Keys.NumPad9 => (char)('0' + (key - Keys.NumPad0)),
        Keys.OemPeriod or Keys.Decimal => '.',
        _ => null,
    };

    /// <summary>What a hotkey that works wherever the focus is does: Alt+T, Alt+I, a page key (<see cref="PageKeys"/>) or a screen key
    /// (<see cref="ScreenKeys"/>). The key itself and the button that underlines its letter (<see cref="ButtonKeys"/>) both come here,
    /// so a button does exactly what its hotkey does. False for any other key.</summary>
    private bool PressHotkey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        bool alt = (keyData & Keys.Alt) == Keys.Alt;
        if (alt && key == Keys.T)
        {
            _squawk = "";
            _announcer.AnnounceImmediate("Squawk: type four digits");
            return true;
        }
        if (alt && key == Keys.I)
        {
            // The A380 window's Alt+I: the transponder IDENT, the cockpit's way (the SQWK page, then its IDENT key).
            int identRmp = Rmp;   // the RMP the keys go to
            _keyWait++;   // its own read-back supersedes a wait still running
            Press(Abandoned().Concat(A350Rmp.IdentKeys), () => IdentAsync(identRmp));
            return true;
        }
        if (keyData == (Keys.Alt | Keys.R))
        {
            PressStbyRadNav();
            return true;
        }
        if (alt && PageKeys.TryGetValue(key, out var page))
        {
            int pageRmp = Rmp;   // the RMP the key goes to
            PressAndWait(pageRmp, Abandoned().Append(page), page);
            _asked = (page, _keyWait);
            return true;
        }
        if (ScreenKeys.TryGetValue(keyData, out var screenKey))
        {
            int keyRmp = Rmp;   // the RMP the key goes to
            PressAndWait(keyRmp, Abandoned().Append(screenKey.Key), screenKey.Name, screenKey.IsPage);
            if (screenKey.IsPage) _asked = (screenKey.Key, _keyWait);
            return true;
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        bool alt = (keyData & Keys.Alt) == Keys.Alt, ctrl = (keyData & Keys.Control) == Keys.Control;
        if (PressHotkey(keyData)) return true;
        // A squawk begun with Alt+T takes its digits wherever the focus is, so Alt+T works the same from a button or the Squawk box
        // as from the list (which takes them below).
        if (_squawk != null && ActiveControl != _list && !alt && !ctrl)
        {
            if (Typed(key) is char digit) { TypeCharacter(digit); return true; }
            if (key == Keys.Back && _squawk.Length > 0) { _squawk = _squawk[..^1]; _announcer.AnnounceImmediate("Deleted"); return true; }
        }
        if ((alt || ctrl) && key is >= Keys.D1 and <= Keys.D3)
        {
            int line = key - Keys.D0;
            if (ctrl)
            {
                _line = line;
                // The digits typed next are this line's frequency: in the Squawk box they would stand after the squawk (OTHH, 2026-12-25), on
                // a button they went nowhere and Enter pressed the button again (OTHH, 2026-12-26).
                if (ActiveControl != _list) ActiveControl = _list;
                string ended = SquawkEnded();
                Press(_entry.MoveTo(line));   // a frequency being typed follows the pick
                _announcer.AnnounceImmediate(ended + (_lines.ElementAtOrDefault(line - 1) is { } l ? $"Line {line}: {l}" : $"Line {line}"));
            }
            else
            {
                int rmp = Rmp;
                _keyWait++;   // its own read-back supersedes a wait still running
                PressTuning(line, Abandoned().Append(A350Rmp.ActivationKey(line)), () => ReadBackAsync(rmp, line, key: A350Rmp.ActivationKey(line)));
            }
            return true;
        }
        if (ActiveControl == _list && !alt && !ctrl)
        {
            if (Typed(key) is char ch)
            {
                TypeCharacter(ch);
                return true;
            }
            switch (key)
            {
                // The RMP's arrows, as the MFD window pages with these keys (the owner, 2026-11-27): no button has them.
                case Keys.PageUp: return PressHotkey(Keys.Control | Keys.Up);
                case Keys.PageDown: return PressHotkey(Keys.Control | Keys.Down);
                case Keys.Enter:
                {
                    _squawk = null;
                    // No lit screen shown (not available, dark, not read yet): no line of it to act on, nothing pressed or typed into
                    // a field the pilot cannot see (final review I3); the row the reader says is why.
                    if (!_screenShown) return true;
                    if (_entry.Typed.Length == 0 && ActOnLine()) return true;
                    if (!TakesFrequency)   // no radio here to load: its line select key is this page's own key
                    {
                        _announcer.AnnounceImmediate("Nothing to press on this line");
                        return true;
                    }
                    int rmp = Rmp, line = _line;
                    string typed = _entry.Typed;
                    string? before = _lines.ElementAtOrDefault(line - 1);
                    _keyWait++;   // its own read-back supersedes a wait still running
                    PressTuning(line, _entry.Load(line), () => ReadBackAsync(rmp, line, after => A350RmpEntry.LoadReadBack(typed, before, after)));
                    return true;
                }
                case Keys.Back:
                {
                    if (_squawk is { Length: > 0 }) { _squawk = _squawk[..^1]; _announcer.AnnounceImmediate("Deleted"); return true; }
                    string dropped = StaleTuningEnded();
                    if (_tuning.Length > 0)
                    {
                        _tuning.Length--;
                        _announcer.AnnounceImmediate(_tuning.Length == 0 ? "Entry empty" : "Entry " + _tuning);
                        if (_tuning.Length == 0) _tuningFor = null;
                    }
                    else
                    {
                        if (_entry.LeftOnRmp) Press(_entry.Abandon());   // "Entry empty" is then true of the RMP too
                        else if (_entry.DeleteLast() is { } clr) Press(new[] { clr });
                        _announcer.AnnounceImmediate(dropped + _entry.Spoken);
                    }
                    return true;
                }
                // The keys that move the list: a squawk begun and left for the list's lines is over.
                case Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End:
                    if (SquawkEnded().Length > 0) _announcer.AnnounceImmediate(SquawkCancelled);
                    break;
            }
        }
        if (keyData == Keys.F5) { _ = RefreshAsync(true); return true; }
        if (keyData == Keys.Escape)
        {
            if (SquawkEnded().Length > 0) { _announcer.AnnounceImmediate(SquawkCancelled); return true; }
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
        Press(_rmp, _entry.Abandon());   // the pump outlives the window
        SayStbyRadNavStillOn(1, 2, 3);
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
