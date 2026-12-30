using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// One G5000 touchscreen controller (GTC) as a list: the page title, its text, one row per
/// button (the knobs are walked, not listed), read through coherent-gtc-agent.js over the Coherent debugger.
/// Enter on a button row presses it; on Active Flight Plan each leg is one row (the waypoint, its
/// altitude and its speed / flight path angle) ending "(menu)", and the context-menu key lists its
/// altitude and speed-and-angle boxes; Ctrl+F / F3 / Shift+F3 search the list; the row under the
/// cursor is spoken when it changes by itself; on a keyboard or keypad page typed keys press the
/// on-screen keys; Ctrl+Left/Right walk the knobs the label bar names and Ctrl+Up/Down turn the
/// selected one (Shift: the outer ring), Ctrl+Enter / Ctrl+Shift+Enter push / hold it, each turn
/// speaking what it changed; Alt+arrows pan the map; Ctrl+Home / Ctrl+Backspace / Ctrl+G
/// press Home / Back / MSG; the two persistent bars every page carries (radios, XPDR / Back / Home / MSG) are
/// their own stop, the Bars list, where Enter presses the row; Ctrl+Space freezes the list and Display; F2 speaks the page title and its text; F5
/// re-reads; Escape closes. The Window options list (one stop, Enter or Space does the selected line) holds the window's
/// switches: the side line swaps the window to the other seat's unit (PFD GTC 1 or 4, MFD GTC 2 or 3), and the
/// freeze line does what Ctrl+Space does.
/// The Display stop reads, live, the display this touchscreen drives: the MFD half it controls (the pane the
/// touchscreen itself names, <see cref="C680DisplayText.MfdSide"/>) or its seat's PFD; on an MFD touchscreen the Top
/// strip stop reads the MFD's navigation data bar. In Display, Page Up / Page Down scroll what the display shows
/// that a touchscreen page scrolls, by that page's own arrows (opening the page first), Enter on a segment line
/// (an airway) presses its Expand option, and the display is read as it then stands; F5 re-reads.
/// </summary>
public sealed class C680GtcForm : Form
{
    /// <summary>Where the Display stop reads from (the seat, and for an MFD touchscreen the half it drives) and,
    /// for an MFD touchscreen, the top strip.</summary>
    public sealed record DisplayFeed(Func<C680Seat.Side, string, Task<C680DisplayText.Read>> Read, Func<Task<List<string>>>? TopStrip);

    private readonly DisplayFeed _feed;
    private readonly DisplayListBox _display;
    private readonly DisplayListBox? _topStrip;
    private readonly System.Windows.Forms.Timer _displayTimer = new() { Interval = DisplayRefreshMs };
    private C680DisplayText.Read _displayRead = C680DisplayText.Read.Empty;
    private bool _displayBusy;
    private bool _focusDisplayOnShow;
    private const int DisplayRefreshMs = 1500;
    // The Flight Plan page sends the inset its new top row 500 ms after its list moves (GtcFlightPlanPage
    // sendFlightPlanTextDataDebounced); the inset then redraws. Read after that, and once more if unchanged.
    private const int InsetSettleMs = 900;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    // A page press. The agent skips a page that is sliding away or covered by a popup, so the new
    // page reads cleanly 150 ms in (measured 2026-09-15); the slide itself takes ~300 ms, and a read
    // after it also has the new page's buttons at their final positions for the next click.
    private const int PressSettleMs = 400;
    private const int KeySettleMs = 250;     // a typed key on a keyboard page
    private const int TurnReads = 3;         // a knob turn reads the page up to this many times, KeySettleMs apart
    private const int FieldSettleMs = 350;   // more, before reading an entry field back: its fill-in lags
    private readonly bool _isMfd;
    private C680Seat.Side _seat;
    private readonly ScreenReaderAnnouncer _announcer;
    // Asked before the window moves to the other seat's unit: false when that unit has its own window.
    private readonly Func<C680Seat.Side, bool> _seatChanging;
    private readonly IntPtr _previousWindow;
    private readonly DisplayListBox _list;
    private readonly ListBox _options;
    private const int SideOption = 0, FreezeOption = 1;
    // The two bars every page carries, as their own stop after the displays (the user's decision, 2026-12-30:
    // a stop, not a Ctrl+R switch that hid them).
    private readonly DisplayListBox _bars;
    private IReadOnlyList<C680GtcRows.GtcRow> _barRows = Array.Empty<C680GtcRows.GtcRow>();
    private CoherentDisplayClient? _client;
    private IReadOnlyList<C680GtcRows.GtcRow> _rows = Array.Empty<C680GtcRows.GtcRow>();   // the listed rows: no knobs
    private IReadOnlyList<C680GtcRows.GtcRow> _knobs = Array.Empty<C680GtcRows.GtcRow>();
    private bool _screenOff;   // the agent reported the screen dark (no avionics power)
    private string _justSpoken = "";   // the last press read-back, so a poll that brings the same text does not repeat it
    private DateTime _justSpokenAt = DateTime.MinValue;

    /// <summary>When this window last read back a press, turn or typed key: the definition's settle leaves that change to it ([C680-45]).</summary>
    internal DateTime LastReadBackUtc => _justSpokenAt;

    /// <summary>What that read-back said: the settle stays quiet only when it said the settled value itself ([C680-45]).</summary>
    internal string LastReadBackText => _justSpoken;
    private string _typed = "";   // what the pilot typed into the current entry field, for Backspace
    // Counts typed keys. OnKeyDown is async, so keys typed faster than a read-back run side by side,
    // and each read the finished field back: "210LB" three times for 210 (live, 2026-12-03). Only
    // the read-back of the latest key speaks.
    private int _keySeq;
    private static readonly TimeSpan OwnChangeWindow = TimeSpan.FromSeconds(1.5);   // how long a read-back counts as just spoken
    // NVDA drops a menu item's focus event raised in the same instant its menu opens: selecting it at
    // once or one message later was never read, 20 to 100 ms later always (measured 2026-12-03 in
    // NVDA's own log, a stand-alone ContextMenuStrip on a list; the menu window is visible at once).
    private const int MenuFocusDelayMs = 100;
    private IReadOnlyList<C680GtcRows.GtcRow> _page = Array.Empty<C680GtcRows.GtcRow>();   // every row, typed keys included: what typing presses
    private string _knobKind = "";   // the selected knob, by its label-bar kind, so it survives a page change
    private string _lastTitle = "";
    private bool _everConnected;
    // How many actions (a press, a turn, a typed key's read-back, a paste, a display scroll) run now: polls are dropped
    // while any runs. A count, not a flag: key handlers overlap, and the first to finish must not clear it for the others.
    private int _actingCount;
    private bool Acting => _actingCount > 0;
    // Ctrl+Space: the list and the Display stop held for review (the user's ask, 2026-12-13: the Traffic display and the
    // Nearest lists change every second or so). Nothing updates or speaks by itself; F5 reads once, and a press, turn or
    // typed key still reads its own result. The same key goes live again.
    private bool _frozen;

    /// <summary>The touchscreen this window holds now (GTC 1 to 4): the First Officer's touchscreen tests run over this
    /// window's own socket when it holds theirs ([C680-4], DBG-9).</summary>
    internal int GtcIndex => C680Seat.GtcIndexFor(_seat, _isMfd);

    /// <summary>Runs an agent call over this window's socket; "" when it has none or is not connected.</summary>
    internal Task<string> InvokeOnViewAsync(string expression)
        => _client is { } c && !IsDisposed ? c.InvokeAsync(expression) : Task.FromResult("");

    public C680GtcForm(bool isMfd, C680Seat.Side seat, ScreenReaderAnnouncer announcer, Func<C680Seat.Side, bool> seatChanging, DisplayFeed feed)
    {
        _isMfd = isMfd; _seat = seat; _announcer = announcer; _seatChanging = seatChanging; _feed = feed;
        _previousWindow = GetForegroundWindow();
        Text = WindowTitle();
        Size = new Size(1000, 620);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        // Window options: one tab stop, a flat list of the window's own switches, each named with its key; Enter or Space
        // does the selected one (the user's ask, 2026-12-13: a list, not a toolbar).
        _options = new ListBox
        {
            Location = new Point(12, 4), Size = new Size(520, 38), IntegralHeight = false,
            AccessibleName = "Window options", TabIndex = 4,
        };
        _options.Items.AddRange(new object[] { "", "" });
        _options.SelectedIndex = 0;
        SyncOptions();

        _list = new DisplayListBox
        {
            Location = new Point(12, 44), Size = new Size(520, 380), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
            AccessibleName = "Touchscreen", SuppressTypeAhead = true, TabIndex = 0
        };
        _bars = new DisplayListBox
        {
            Location = new Point(12, 436), Size = new Size(520, 128), Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
            AccessibleName = "Bars", Name = "Bars", SuppressTypeAhead = true, TabIndex = 3
        };
        _display = new DisplayListBox
        {
            Location = new Point(544, 44), Size = new Size(430, isMfd ? 380 : 520),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = "Display", Name = "Display", TabIndex = 1, SelectFirstOnPopulate = true
        };
        _display.SetText($"Reading the {(isMfd ? "MFD" : "PFD")}…");
        Controls.Add(_options); Controls.Add(_list); Controls.Add(_bars); Controls.Add(_display);
        if (isMfd && feed.TopStrip != null)
        {
            _topStrip = new DisplayListBox
            {
                Location = new Point(544, 436), Size = new Size(430, 128),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AccessibleName = "Top strip", Name = "Top strip", TabIndex = 2, SelectFirstOnPopulate = true
            };
            _topStrip.SetText("Reading the MFD…");
            Controls.Add(_topStrip);
        }
        ShowStatus("connecting");

        _displayTimer.Tick += async (_, _) => { if (!_frozen) await RefreshDisplayAsync(); };
        Shown += async (_, _) =>
        {
            if (_focusDisplayOnShow) _display.Focus(); else _list.Focus();
            Connect();
            await RefreshDisplayAsync();
            _displayTimer.Start();
        };
        FormClosing += (_, _) =>
        {
            _displayTimer.Stop();
            _client?.Dispose(); _client = null;
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _displayTimer.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Puts the cursor on the Display stop: now if the window shows, else as it opens (Alt+S, output Alt+P).</summary>
    public void FocusDisplay()
    {
        _focusDisplayOnShow = true;
        if (Visible && IsHandleCreated) _display.Focus();
    }

    /// <summary>The MFD half this touchscreen drives now ("left", "right"), as it names it; its seat's half if it does not say.</summary>
    private async Task<string> MfdSideAsync()
    {
        string fallback = _seat == C680Seat.Side.Copilot ? "right" : "left";
        var client = _client;
        if (!_isMfd || client == null) return fallback;
        return C680DisplayText.MfdSide(await client.InvokeAsync("__MSFSBA_GTC.displayPane ? __MSFSBA_GTC.displayPane() : ''")) ?? fallback;
    }

    private async Task<C680DisplayText.Read> ReadDisplayNowAsync()
    {
        try { return await _feed.Read(_seat, await MfdSideAsync()); }
        catch (Exception ex) { Log.Warn("C680 GTC", $"{Text}: display read: {ex.Message}"); return C680DisplayText.Read.Empty; }
    }

    private void ApplyDisplay(C680DisplayText.Read read)
    {
        _displayRead = read;
        if (read.Rows.Count == 0) { _display.SetText($"The {(_isMfd ? "MFD" : "PFD")} is not answering (dark, or still connecting)."); return; }
        _display.SetLines(read.Rows);
    }

    /// <summary>The Display and Top strip stops read again: every 1.5 s, on F5, and after a scroll. A read in progress is not doubled.</summary>
    private async Task RefreshDisplayAsync()
    {
        if (_displayBusy || IsDisposed) return;
        _displayBusy = true;
        try
        {
            var read = await ReadDisplayNowAsync();
            if (IsDisposed) return;
            ApplyDisplay(read);
            if (_topStrip != null && _feed.TopStrip != null)
            {
                List<string> strip;
                try { strip = await _feed.TopStrip(); } catch { strip = new List<string>(); }
                if (IsDisposed) return;
                if (strip.Count == 0) _topStrip.SetText("The MFD is not answering (dark, or still connecting).");
                else _topStrip.SetLines(strip);
            }
        }
        finally { _displayBusy = false; }
    }

    /// <summary>
    /// Opens, on this touchscreen, the page that drives <paramref name="part"/> of the display (Home, then the page's own
    /// Home button), as a pilot would. Null when it drives it now; else what to tell the pilot.
    /// </summary>
    private async Task<string?> OpenControllerAsync(CoherentDisplayClient client, string part)
    {
        string r = "";
        for (int step = 0; step < 4; step++)
        {
            r = await client.InvokeAsync($"__MSFSBA_GTC.openController({Js(part)})");
            if (Gone(client)) return "";
            if (r == "open") return null;
            if (r is not ("home" or "pressed")) break;
            await Task.Delay(PressSettleMs);
            if (Gone(client)) return "";
        }
        if (r == "none") return C680DisplayText.NothingScrolls;
        if (r.Length == 0) return "The touchscreen did not answer";
        string title = await client.InvokeAsync($"__MSFSBA_GTC.controllerTitle({Js(part)})");
        return $"The {(title.Length > 0 ? title : "touchscreen")} page could not be opened from this touchscreen";
    }

    /// <summary>After the touchscreen moved under a display action: its list re-read, its new title taken as already said.</summary>
    private async Task ResyncTouchscreen(CoherentDisplayClient client)
    {
        var rows = await client.ScrapeNowAsync();
        if (Gone(client)) return;
        ApplyRows(rows);
        _lastTitle = C680GtcRows.TitleOf(_rows);
    }

    private bool _displayActing;   // a scroll or expand runs: a second key waits for nothing and is dropped

    /// <summary>
    /// Takes the Display for a scroll or expand: false when one already runs. A background read in progress is waited
    /// out (it takes well under a second), never a reason to drop the key: a Page Up that met the 1.5 s refresh was
    /// silently lost (live check 2026-12-11).
    /// </summary>
    private async Task<bool> TakeDisplayAsync()
    {
        if (_displayActing) return false;
        _displayActing = true;
        for (int i = 0; _displayBusy && i < 60 && !IsDisposed; i++) await Task.Delay(50);
        _displayBusy = true; _actingCount++;
        return true;
    }

    private void ReleaseDisplay() { _actingCount--;_displayBusy = false; _displayActing = false; }

    /// <summary>Reads the display until its scrolling part changes from <paramref name="before"/> (twice at most).</summary>
    private async Task<C680DisplayText.Read> ReadAfterChangeAsync(IReadOnlyList<string> before)
    {
        var read = C680DisplayText.Read.Empty;
        for (int i = 0; i < 2; i++)
        {
            await Task.Delay(InsetSettleMs);
            if (IsDisposed) return read;
            read = await ReadDisplayNowAsync();
            if (!read.ScrollRows.SequenceEqual(before)) break;
        }
        return read;
    }

    /// <summary>
    /// Page Up / Page Down in the Display stop: the touchscreen page that drives the display's scrolling part is opened
    /// if it is not (that alone shows its list from its top), its own arrow is pressed, and the part is read as it now
    /// stands. Says so when nothing on the display scrolls, or the list is at that end.
    /// </summary>
    private async Task ScrollDisplay(int dir)
    {
        var client = _client;
        if (client == null || !await TakeDisplayAsync()) return;
        try
        {
            var before = await ReadDisplayNowAsync();
            if (IsDisposed) return;
            if (before.ScrollPart.Length == 0) { _announcer.AnnounceImmediate(C680DisplayText.NothingScrolls); return; }
            string? refused = await OpenControllerAsync(client, before.ScrollPart);
            if (Gone(client)) return;
            if (refused != null) { if (refused.Length > 0) _announcer.AnnounceImmediate(refused); return; }
            string r = await client.InvokeAsync(FormattableString.Invariant($"__MSFSBA_GTC.scrollArrow({dir})"));
            if (Gone(client)) return;
            var after = await ReadAfterChangeAsync(before.ScrollRows);
            if (IsDisposed) return;
            ApplyDisplay(after);
            await ResyncTouchscreen(client);
            bool changed = !after.ScrollRows.SequenceEqual(before.ScrollRows);
            // Opening the page can move the part by itself (it then shows the page's list from its top): that is a change too.
            if (changed) SayResult(string.Join(". ", after.ScrollRows));
            else if (r is "ok" or "end") _announcer.AnnounceImmediate(C680DisplayText.AtEnd(dir));
            else _announcer.AnnounceImmediate("The touchscreen shows no scroll arrows");
        }
        finally { ReleaseDisplay(); }
    }

    /// <summary>
    /// Enter in the Display stop on a line the touchscreen page lists as a segment (an airway): that page is opened if
    /// it is not, the segment's row pressed, its Expand option pressed (Collapse when expanded), and the display's
    /// scrolling part read as it now stands.
    /// </summary>
    private async Task ExpandDisplayLine()
    {
        var client = _client;
        if (client == null) return;
        int i = _display.SelectedIndex;
        string line = i >= 0 && i < _display.Items.Count ? _display.Items[i]?.ToString() ?? "" : "";
        var read = _displayRead;
        if (!read.Expandable.Contains(line) || read.ScrollPart.Length == 0) { _announcer.AnnounceImmediate("Nothing to expand on this line"); return; }
        if (!await TakeDisplayAsync()) return;
        try
        {
            string? refused = await OpenControllerAsync(client, read.ScrollPart);
            if (Gone(client)) return;
            if (refused != null) { if (refused.Length > 0) _announcer.AnnounceImmediate(refused); return; }
            if (await client.InvokeAsync($"__MSFSBA_GTC.pressRow({Js(line)})") != "ok")
            {
                if (!Gone(client)) { await ResyncTouchscreen(client); _announcer.AnnounceImmediate($"{line} is not on the touchscreen page"); }
                return;
            }
            await Task.Delay(PressSettleMs);
            if (Gone(client)) return;
            string pressed = await client.InvokeAsync("__MSFSBA_GTC.pressExpand()");
            if (Gone(client)) return;
            if (pressed.Length == 0)
            {
                await Task.Delay(PressSettleMs);
                if (!Gone(client)) { await ResyncTouchscreen(client); _announcer.AnnounceImmediate("This line has no Expand option"); }
                return;
            }
            var after = await ReadAfterChangeAsync(read.ScrollRows);
            if (IsDisposed) return;
            ApplyDisplay(after);
            await ResyncTouchscreen(client);
            SayResult(pressed + ". " + string.Join(". ", after.ScrollRows));
        }
        finally { ReleaseDisplay(); }
    }

    /// <summary>
    /// One selected line naming the screen and its state ("MFD touchscreen, connecting"): a
    /// listbox with nothing selected made NVDA add "not selected" to the old placeholder sentence.
    /// </summary>
    private void ShowStatus(string state)
    {
        _list.SetText($"{(_isMfd ? "MFD" : "PFD")} touchscreen, {state}");
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _barRows = Array.Empty<C680GtcRows.GtcRow>();
        ShowNoBars(state);
    }

    /// <summary>The Bars stop with nothing to list: one selected line saying why, as the touchscreen list does.</summary>
    private void ShowNoBars(string state)
    {
        _bars.SetText($"Bars, {state}");
        if (_bars.Items.Count > 0) _bars.SelectedIndex = 0;
    }

    private string WindowTitle() => $"{(_isMfd ? "MFD" : "PFD")} Touchscreen, {_seat} side";

    private void Connect()
    {
        _client?.Dispose();
        int index = C680Seat.GtcIndexFor(_seat, _isMfd);
        var client = new CoherentDisplayClient($"WTG3000_GTC_{index}", 1000, "coherent-gtc-agent.js");
        client.RowsUpdated += rows =>
        {
            if (Gone(client) || Acting || _frozen) return;
            // Only the touchscreen window last used says a change it sees by itself: two windows on one shared value (both
            // PFDs' nav source on 2020) said one press twice (live recheck 2026-12-06).
            bool speaks = _lastUsed == null || _lastUsed == this || _lastUsed.IsDisposed;
            bool wasOff = _screenOff;
            int selBefore = _list.SelectedIndex;
            var rowBefore = RowAt(selBefore);
            int barBefore = _bars.SelectedIndex;
            var barRowBefore = BarAt(barBefore);
            string titleBefore = C680GtcRows.TitleOf(_rows);
            string layerBefore = C680GtcRows.LayerOf(_page);
            ApplyRows(rows);
            // A popup opened or closed by itself under the same title: ApplyRows moved the cursor to
            // the top, so say where it went (the popup's text, or the page's title once it closed),
            // as a press that opens one does (the user's go-ahead to try it, 2026-12-03).
            string layerSaid = _everConnected && !_screenOff ? C680GtcRows.LayerChangeSpeech(layerBefore, titleBefore, _page, _rows) : "";
            if (layerSaid.Length > 0) { if (speaks) _announcer.Announce(layerSaid); }
            // The row under the cursor changed by itself (an ACARS request's "In Progress" turning
            // "Ready for Import"): speak its new text once, unless it is the press read-back just
            // spoken. A time window after every press silenced this change, which came within 1.5 s
            // of the request (live, 2026-12-03).
            // In the Bars stop it is the bar row under the cursor (a COM frequency tuned from elsewhere).
            else if (_everConnected && !_screenOff && _bars.Focused)
            {
                string said = _bars.SelectedIndex == barBefore ? C680GtcRows.CursorRowChange(barRowBefore, BarAt(barBefore), JustSpoken()) : "";
                if (said.Length > 0 && speaks) _announcer.Announce(said);
            }
            else if (_everConnected && !_screenOff && C680GtcRows.TitleOf(_rows) == titleBefore && _list.SelectedIndex == selBefore)
            {
                string said = C680GtcRows.CursorRowChange(rowBefore, RowAt(selBefore), JustSpoken());
                if (said.Length > 0 && speaks) _announcer.Announce(said);
            }
            // Power lost while the window is open is a background change: say it once.
            if (speaks && _everConnected && _screenOff && !wasOff) _announcer.Announce($"{(_isMfd ? "MFD" : "PFD")} touchscreen, not powered");
            string title = C680GtcRows.TitleOf(_rows);
            if (speaks && _everConnected && title != _lastTitle && title.Length > 0) _announcer.Announce(title);
            _lastTitle = title;
            _everConnected = true;
        };
        client.Error += msg => { if (!Gone(client) && !_everConnected) _list.SetText(msg); };
        _client = client;
        client.Start();
    }

    private C680GtcRows.GtcRow? RowAt(int i) => i >= 0 && i < _rows.Count ? _rows[i] : null;

    private C680GtcRows.GtcRow? BarAt(int i) => i >= 0 && i < _barRows.Count ? _barRows[i] : null;

    private string JustSpoken() => DateTime.UtcNow - _justSpokenAt <= OwnChangeWindow ? _justSpoken : "";

    /// <summary>A press or turn read-back: spoken at once, and remembered so a poll does not repeat it.</summary>
    private void SayResult(string text)
    {
        _justSpoken = text; _justSpokenAt = DateTime.UtcNow;
        _announcer.AnnounceImmediate(text);
    }

    private readonly List<(string text, DateTime at)> _turnReadBacks = new();

    /// <summary>A knob turn's read-back: said as any result, and kept with its time, since a run of turns says many values and
    /// the settle may bring any of them after the run ([C680-45]).</summary>
    private void SayTurn(string text)
    {
        var now = DateTime.UtcNow;
        _turnReadBacks.RemoveAll(r => (now - r.at).TotalMilliseconds >= Aircraft.Citation680.SkywardC680Definition.OwnWriteGraceMs);
        _turnReadBacks.Add((text, now));
        SayResult(text);
    }

    /// <summary>What this window's knob turns read back within <paramref name="withinMs"/>: the settle leaves those values to it ([C680-45]).</summary>
    internal IReadOnlyList<string> TurnReadBacksWithin(DateTime now, int withinMs)
        => _turnReadBacks.Where(r => (now - r.at).TotalMilliseconds < withinMs).Select(r => r.text).ToList();

    /// <summary>
    /// After a typed key or Backspace with the cursor on an entry field: wait for the lookup's fill-in
    /// to settle ("EGK, BRAZIL" before "EGKA, Shoreham", measured 2026-12-03), read once more, and
    /// speak the field if it changed. Polls are held off meanwhile, so the change is spoken once.
    /// A key typed after this one (<paramref name="seq"/> no longer the latest) speaks instead.
    /// </summary>
    private async Task SpeakFieldAfterKey(int at, C680GtcRows.GtcRow? before, bool interrupt, int seq)
    {
        var client = _client;
        if (before == null || before.Kind != C680GtcRows.Kind.Text || client == null) return;
        _actingCount++;
        try
        {
            await Task.Delay(FieldSettleMs);
            if (seq != _keySeq || Gone(client)) return;
            var rows = await client.ScrapeNowAsync();
            if (Gone(client)) return;
            ApplyRows(rows);
        }
        finally { _actingCount--; }
        if (seq != _keySeq || _list.SelectedIndex != at) return;
        string said = C680GtcRows.CursorRowChange(before, RowAt(at));
        if (said.Length == 0) return;
        if (interrupt) SayResult(said);
        else { _justSpoken = said; _justSpokenAt = DateTime.UtcNow; _announcer.Announce(said); }
    }

    /// <summary>
    /// True when the window closed (Escape during a press) or the Side combo swapped the client while an
    /// action awaited: the action stops instead of reading a disposed or the other unit's client.
    /// </summary>
    private bool Gone(CoherentDisplayClient client) => IsDisposed || client != _client;

    /// <summary>
    /// Re-read after an action the page refused: a poll that arrived while it ran was dropped (Acting), and the
    /// client pushes again only on the next change, so the list would keep naming buttons by stale positions.
    /// </summary>
    private async Task Reread(CoherentDisplayClient client)
    {
        var rows = await client.ScrapeNowAsync();
        if (!Gone(client)) ApplyRows(rows);
    }

    private void ApplyRows(IReadOnlyList<string> rows)
    {
        if (C680GtcRows.IsScreenOff(rows))
        {
            bool already = _screenOff;
            _screenOff = true;
            _rows = _page = _knobs = Array.Empty<C680GtcRows.GtcRow>();
            if (!already) ShowStatus("not powered");
            return;
        }
        _screenOff = false;
        var parsed = C680GtcRows.Parse(rows);
        string oldTitle = C680GtcRows.TitleOf(_rows);
        string oldLayer = C680GtcRows.LayerOf(_page), newLayer = C680GtcRows.LayerOf(parsed);
        _knobs = C680GtcRows.Knobs(parsed);
        _page = parsed;
        _rows = C680GtcRows.Listed(C680GtcRows.WithoutBars(parsed), parsed);
        // The bars are on every page: the Bars cursor stays on its row number through a page change.
        _barRows = C680GtcRows.Bars(parsed);
        int keepBar = _bars.SelectedIndex;
        if (_barRows.Count == 0) ShowNoBars("none on this page");
        else
        {
            _bars.SetLines(_barRows.Select(r => r.Display).ToList());
            if (_bars.SelectedIndex < 0) _bars.SelectedIndex = Math.Clamp(keepBar, 0, _bars.Items.Count - 1);
        }
        string newTitle = C680GtcRows.TitleOf(_rows);
        int keep = _list.SelectedIndex;
        _list.SetLines(_rows.Select(r => r.Display).ToList());
        // A new page starts at its top: the old row number pointed into a different page (MFD Home's
        // row 22 became COM1, Add Origin's row 6 became Backspace; measured 2026-12-03).
        // So does a popup that keeps the title (Remove Waypoint's "Remove LARGA?" left the cursor on
        // row 8, in the radio bar), told by the agent's layer number.
        bool newPage = oldTitle.Length > 0 && newTitle.Length > 0 && newTitle != oldTitle;
        bool layerMoved = oldLayer.Length > 0 && newLayer.Length > 0 && newLayer != oldLayer;
        if ((newPage || layerMoved) && _list.Items.Count > 0) { _typed = ""; _list.SelectedIndex = 0; return; }
        if (keep >= 0 && keep < _list.Items.Count && _list.SelectedIndex < 0) _list.SelectedIndex = keep;
        if (_list.SelectedIndex < 0 && _list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    /// <summary>The touchscreen window last brought to the front or typed in: the one that says a change every open window
    /// sees (with the sim in front no window is active, so the last one used speaks).</summary>
    private static C680GtcForm? _lastUsed;

    protected override void OnActivated(EventArgs e)
    {
        _lastUsed = this;
        base.OnActivated(e);
    }

    /// <summary>A key let go, or the window left: a held knob turns no further than the turn in flight ([C680-55]).</summary>
    protected override void OnKeyUp(KeyEventArgs e)
    {
        _turns.Release();
        base.OnKeyUp(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        _turns.Release();
        base.OnDeactivate(e);
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12;
    private static bool HeldNow(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    protected override async void OnKeyDown(KeyEventArgs args)
    {
        _lastUsed = this;
        if (_client == null) { base.OnKeyDown(args); return; }
        // The key with only the modifiers physically held now: WinForms takes them from the UI thread's key state, which
        // can keep a Ctrl whose release went to another window. A plain Enter then read as Ctrl+Enter, a knob push, and
        // the knob's new label ("COM2 Freq, push 1–2, hold swap") was spoken with no knob touched (2026-12-11 13:26:50).
        var e = new KeyEventArgs(C680GtcRows.WithHeldModifiers(args.KeyData, HeldNow(VkControl), HeldNow(VkShift), HeldNow(VkMenu)));
        // Every branch marks the key handled before its first await, so the flags are copied as the handler returns to WinForms.
        var running = OnKey(e);
        if (e.Handled) args.Handled = true;
        if (e.SuppressKeyPress) args.SuppressKeyPress = true;
        await running;
    }

    private async Task OnKey(KeyEventArgs e)
    {
        if (_client == null) return;
        if (e.KeyData == Keys.Escape) { e.Handled = true; Close(); return; }
        if (e.KeyData == (Keys.Control | Keys.Space)) { e.Handled = true; e.SuppressKeyPress = true; await ToggleFrozen(); return; }
        // The Display and Top strip stops take their own keys only: typed keys there never press the touchscreen.
        if (_display.Focused || _topStrip?.Focused == true)
        {
            if (e.KeyData == Keys.F5) { e.Handled = true; e.SuppressKeyPress = true; await RefreshDisplayAsync(); return; }
            if (_display.Focused && e.KeyData is Keys.PageUp or Keys.PageDown)
            {
                e.Handled = true; e.SuppressKeyPress = true;
                await ScrollDisplay(e.KeyData == Keys.PageUp ? -1 : 1);
                return;
            }
            if (_display.Focused && e.KeyData == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; await ExpandDisplayLine(); return; }
            base.OnKeyDown(e);
            return;
        }
        if (e.KeyData == Keys.F5) { e.Handled = true; await Reread(_client); return; }
        if (e.KeyData == Keys.F2)
        {
            e.Handled = true;
            var client = _client;
            await Reread(client);
            if (!Gone(client)) _announcer.AnnounceImmediate(C680GtcRows.PageSummary(_rows));
            return;
        }
        if (e.KeyData == (Keys.Control | Keys.F)) { e.Handled = true; e.SuppressKeyPress = true; AskFind(); return; }
        if (e.KeyData == Keys.Apps || e.KeyData == (Keys.Shift | Keys.F10)) { e.Handled = true; e.SuppressKeyPress = true; await ShowRowMenu(); return; }
        if (e.KeyCode == Keys.F3 && !e.Control && !e.Alt) { e.Handled = true; FindNext(forward: !e.Shift); return; }
        if (_options.Focused && !e.Control && !e.Alt)
        {
            if (e.KeyData is Keys.Enter or Keys.Space) { e.Handled = true; e.SuppressKeyPress = true; await DoOption(_options.SelectedIndex); return; }
            base.OnKeyDown(e); return;   // the list takes its own keys
        }

        var knob = C680GtcRows.KeyToKnobCommand(e.KeyData);
        if (knob != null) { e.Handled = true; e.SuppressKeyPress = true; await Knob(knob); return; }
        if (e.KeyData == (Keys.Control | Keys.Home)) { e.Handled = true; await PressHome(); return; }
        // Back turns into Cancel once a key is typed on a lookup keyboard (measured 2026-12-03).
        if (e.KeyData == (Keys.Control | Keys.Back)) { e.Handled = true; await Act("(__MSFSBA_GTC.press('Back') === 'ok' ? 'ok' : __MSFSBA_GTC.press('Cancel'))", "Back"); return; }
        if (e.KeyData == (Keys.Control | Keys.G)) { e.Handled = true; await PressMessageSlot(); return; }

        bool keyboard = C680GtcRows.IsKeyboardPage(_page);
        if (e.KeyData == (Keys.Control | Keys.V)) { e.Handled = true; e.SuppressKeyPress = true; await Paste(keyboard); return; }
        // Enter presses the selected row, on a keyboard page too: the screen's own Enter is a listed
        // row, and Enter on Find used to press it instead (the user's choice, 2026-12-03).
        if (e.KeyData == Keys.Enter)
        {
            bool inBars = _bars.Focused;
            var from = inBars ? _barRows : _rows;
            int i = inBars ? _bars.SelectedIndex : _list.SelectedIndex;
            if (i >= 0 && i < from.Count && from[i].Kind == C680GtcRows.Kind.Button)
            {
                e.Handled = true; e.SuppressKeyPress = true;
                var b = from[i];
                if (!b.Enabled) { _announcer.AnnounceImmediate(b.Label + " is disabled"); return; }
                await Act(FormattableString.Invariant($"__MSFSBA_GTC.click({b.ButtonIndex}, {Js(b.Label)})"), b.Label, pressedIndex: i, inBars: inBars);
                return;
            }
        }
        var label = C680GtcRows.KeyToButtonLabel(e.KeyData, keyboard, _page);
        if (label != null)
        {
            e.Handled = true; e.SuppressKeyPress = true;
            if (C680GtcRows.IsBackspaceKey(label))
            {
                // Typing is silent, but what a Backspace removed is spoken (the user's ask, 2026-12-03).
                // What the pilot typed is remembered: the lookup fills in a match as you type ("EGK"
                // shows "EGKA"), so the field's text alone cannot say which letter went. A field the
                // pilot did not type into here (a frequency already showing) falls back to its text.
                // Then, with the cursor on the field, the field as it now reads, after the letter: a
                // change on the cursor row is spoken (the user, 2026-12-03).
                int bsSeq = ++_keySeq;
                var before = _page;
                int bsAt = _list.SelectedIndex;
                var fieldBeforeBs = RowAt(bsAt);
                if (!await Act($"__MSFSBA_GTC.press({Js(label)})", label, speak: false, settleMs: KeySettleMs)) return;
                string removed;
                if (_typed.Length > 0) { removed = _typed.Substring(_typed.Length - 1); _typed = _typed.Substring(0, _typed.Length - 1); }
                else removed = C680GtcRows.RemovedByBackspace(before, _page);
                if (removed.Length > 0) SayResult(removed == " " ? "space" : removed);
                await SpeakFieldAfterKey(bsAt, fieldBeforeBs, interrupt: false, bsSeq);
                return;
            }
            // With the cursor on the entry field, the field is read back as it changes ("EGKA,
            // Shoreham"): typing is otherwise silent (the user's ask, 2026-12-03).
            int seq = ++_keySeq;
            int at = _list.SelectedIndex;
            var fieldBefore = RowAt(at);
            if (await Act($"__MSFSBA_GTC.press({Js(label)})", label, speakTitleChange: false, settleMs: KeySettleMs))
            {
                _typed += label == "SPC" ? " " : label;
                await SpeakFieldAfterKey(at, fieldBefore, interrupt: true, seq);
            }
            return;
        }
        if (keyboard && (e.KeyCode is Keys.OemPeriod or Keys.Decimal) && !e.Control && !e.Alt)
        {
            e.Handled = true; e.SuppressKeyPress = true;   // this keypad places the decimal itself
            return;
        }
        base.OnKeyDown(e);
    }

    /// <summary>
    /// Drive the page, wait for it to settle, re-read, and say what changed: the new page title; else,
    /// for a pressed row whose button was relabelled by the press ("Nav Source FMS" → "Nav Source
    /// LOC1"), the new label; else what was pressed.
    /// </summary>
    /// <returns>True when the touchscreen took the action.</returns>
    /// <summary>The agent gave an empty answer (a timeout or a dropped view): said, and logged with what was sent so it can be traced.</summary>
    private void NoAnswer(string sent)
    {
        Log.Warn("C680 GTC", $"{Text}: the touchscreen did not answer {sent} (layer '{C680GtcRows.LayerOf(_page)}')");
        _announcer.AnnounceImmediate("The touchscreen did not answer");
    }

    private async Task<bool> Act(string expr, string spoken, bool speak = true, bool speakTitleChange = true, int pressedIndex = -1, int settleMs = PressSettleMs, bool inBars = false)
    {
        var client = _client;
        if (client == null) return false;
        _actingCount++;
        // A press in the Bars stop is read back against the bars' own rows (COM1's MIC, MON), and leaves the touchscreen cursor alone.
        var rowsBefore = inBars ? _barRows : _rows;
        int countBefore = rowsBefore.Count;
        string layerBefore = C680GtcRows.LayerOf(_page);
        try
        {
            string r = await client.InvokeAsync(expr);
            if (Gone(client)) return false;
            if (r == "home")
            {
                await Reread(client);
                if (!Gone(client)) _announcer.AnnounceImmediate("Already on " + C680GtcRows.TitleOf(_rows));
                return false;
            }
            if (r == "none" || r == "stale")
            {
                _announcer.AnnounceImmediate(spoken + " is not on this page");
                await Reread(client);   // a poll dropped while Acting would leave the list stale
                return false;
            }
            if (r.Length == 0) { NoAnswer(expr); return false; }
            await Task.Delay(settleMs);
            if (Gone(client)) return false;
            var rows = await client.ScrapeNowAsync();
            if (Gone(client)) return false;
            ApplyRows(rows);
            string title = C680GtcRows.TitleOf(_rows);
            bool titleChanged = title != _lastTitle && title.Length > 0;
            _lastTitle = title;
            // A popup that opened under the same title ("Remove LARGA?" over Waypoint Options): its own text.
            string layer = C680GtcRows.LayerOf(_page);
            // The pressed button still on the same layer (a tab, a toggle): the cursor stays on it, wherever its page
            // moved it (C680GtcRows.PressedRowAfter). A popup that opened or closed starts at its top, as before.
            if (layer == layerBefore && !inBars)
            {
                int stay = C680GtcRows.PressedRowAfter(rowsBefore, pressedIndex, _rows);
                if (stay >= 0 && stay < _list.Items.Count) _list.SelectedIndex = stay;
            }
            string popupText = layer != layerBefore && layer is not ("" or "0") ? C680GtcRows.FirstText(_rows) : "";
            if (!speak) return true;
            if (titleChanged && speakTitleChange) SayResult(title);
            else if (!speakTitleChange) { /* typed key: the screen reader already spoke the keystroke */ }
            else if (popupText.Length > 0) SayResult(popupText);
            else SayResult(C680GtcRows.SpokenAfterPress(inBars ? _barRows : _rows, pressedIndex, spoken, countBefore, layer == layerBefore ? rowsBefore : null));
            return true;
        }
        finally { _actingCount--; }
    }

    private bool _goingHome;

    /// <summary>Ctrl+Home. A press while one is running is the same press; on a home page, which has no Home button,
    /// it says which page this is.</summary>
    private async Task PressHome()
    {
        if (_goingHome) return;
        _goingHome = true;
        try { await Act("__MSFSBA_GTC.pressHome()", "Home"); }
        finally { _goingHome = false; }
    }

    private static C680Seat.Side Other(C680Seat.Side s) => s == C680Seat.Side.Copilot ? C680Seat.Side.Pilot : C680Seat.Side.Copilot;

    /// <summary>The Window options as the window stands: the side option names the side it switches to, the
    /// freeze switch says on or off.</summary>
    private void SyncOptions()
    {
        int selected = _options.SelectedIndex;
        _options.BeginUpdate();
        _options.Items[SideOption] = Other(_seat) == C680Seat.Side.Copilot ? "Switch to the copilot's touchscreen" : "Switch to the pilot's touchscreen";
        _options.Items[FreezeOption] = $"Freeze screen updates (Ctrl+Space): {(_frozen ? "on" : "off")}";
        _options.SelectedIndex = selected;
        _options.EndUpdate();
    }

    /// <summary>Enter or Space in Window options: does the selected option.</summary>
    private Task DoOption(int index)
    {
        switch (index)
        {
            case SideOption: SwitchSeat(); return Task.CompletedTask;
            case FreezeOption: return ToggleFrozen();
            default: return Task.CompletedTask;
        }
    }

    /// <summary>The side button: this window becomes the other seat's unit. The window title says which. The owner moves
    /// the window to that unit first, and refuses when the unit has a window of its own: one socket per view ([C680-4], DBG-9).</summary>
    private void SwitchSeat()
    {
        var next = Other(_seat);
        if (!_seatChanging(next))
        {
            _announcer.AnnounceImmediate($"The {(next == C680Seat.Side.Copilot ? "copilot's" : "pilot's")} {(_isMfd ? "MFD" : "PFD")} touchscreen is open in another window");
            return;
        }
        _seat = next; Text = WindowTitle(); _lastTitle = ""; _everConnected = false; _frozen = false;
        SyncOptions();
        Connect();
        _ = RefreshDisplayAsync();
        _announcer.AnnounceImmediate(WindowTitle());
    }

    /// <summary>
    /// Ctrl+Space: hold the list and the Display stop as they read now, or go live again. Going live reads both once,
    /// silently (the page title included, so the next poll does not say it as new), then says "Live".
    /// </summary>
    private async Task ToggleFrozen()
    {
        _frozen = !_frozen;
        SyncOptions();
        if (_frozen) { _announcer.AnnounceImmediate("Frozen"); return; }
        var client = _client;
        if (client != null)
        {
            var rows = await client.ScrapeNowAsync();
            if (Gone(client)) return;
            if (!_frozen) { ApplyRows(rows); _lastTitle = C680GtcRows.TitleOf(_rows); }
        }
        if (!_frozen) await RefreshDisplayAsync();
        if (!_frozen && !IsDisposed) _announcer.AnnounceImmediate("Live");
    }

    /// <summary>
    /// Ctrl+G: the bottom bar's message slot, whatever button it holds now (MSG while there are system messages, else
    /// CPDLC or ACARS), found by the slot in the agent, never by a label.
    /// </summary>
    private async Task PressMessageSlot()
    {
        var client = _client;
        if (client == null) return;
        string slot = await client.InvokeAsync("__MSFSBA_GTC.messageSlot ? __MSFSBA_GTC.messageSlot() : ''");
        if (Gone(client)) return;
        if (slot.Length == 0) { _announcer.AnnounceImmediate("The message button is not showing"); return; }
        const string disabled = " (disabled)";
        if (slot.EndsWith(disabled, StringComparison.Ordinal)) { _announcer.AnnounceImmediate(slot[..^disabled.Length] + " is disabled"); return; }
        await Act("__MSFSBA_GTC.pressMessageSlot()", slot);
    }

    /// <summary>
    /// Ctrl+V on a keyboard or keypad page: the clipboard's text typed on the touchscreen's own keys, one press each
    /// (a frequency, an identifier), then the field read back once as typing reads it. Nothing is pressed when a
    /// character has no key; the window says which.
    /// </summary>
    private async Task Paste(bool keyboard)
    {
        var client = _client;
        if (client == null) return;
        if (!keyboard) { _announcer.AnnounceImmediate("No keyboard on this page"); return; }
        string text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
        catch (System.Runtime.InteropServices.ExternalException) { }
        var labels = C680GtcRows.PasteLabels(text, _page, out char? refused);
        if (refused != null) { _announcer.AnnounceImmediate($"Cannot type {refused} here"); return; }
        if (labels.Count == 0) { _announcer.AnnounceImmediate("Nothing to paste"); return; }
        ++_keySeq;
        var pageBefore = _page;
        _actingCount++;
        try
        {
            foreach (var label in labels)
            {
                string r = await client.InvokeAsync($"__MSFSBA_GTC.press({Js(label)})");
                if (Gone(client)) return;
                if (r is "none" or "stale" or "") { _announcer.AnnounceImmediate($"{label} is not on this page"); await Reread(client); return; }
                _typed += label == "SPC" ? " " : label;
                await Task.Delay(PasteKeyGapMs);
            }
            // The field as it now reads, wherever the cursor is (typing reads it only with the cursor on it; a paste is
            // one action and says its result once, CORE-7).
            await Task.Delay(FieldSettleMs);
            if (Gone(client)) return;
            var rows = await client.ScrapeNowAsync();
            if (Gone(client)) return;
            ApplyRows(rows);
        }
        finally { _actingCount--; }
        string said = C680GtcRows.ChangedAfterTurn(pageBefore, _page);
        SayResult(said.Length > 0 ? said : "Pasted " + string.Concat(labels.Select(l => l == "SPC" ? " " : l)));
    }

    /// <summary>Between two pasted keys: the page takes each press before the next (one frame is enough; a margin).</summary>
    private const int PasteKeyGapMs = 60;

    /// <summary>
    /// Walk, turn, push or hold the knobs the label bar names on this page. A turn speaks what it
    /// changed on the page ("STBY 124.855"), else what the agent reads for the knob (a radio
    /// volume), else the knob's name; a push or hold is spoken like a press.
    /// </summary>
    private async Task Knob(string command)
    {
        var client = _client;
        if (client == null) return;
        if (_knobs.Count == 0) { _announcer.AnnounceImmediate("No knobs on this page"); return; }
        int at = Math.Max(0, _knobs.ToList().FindIndex(k => k.KnobKind == _knobKind));
        if (command is "prev" or "next")
        {
            at = (at + (command == "next" ? 1 : _knobs.Count - 1)) % _knobs.Count;
            var picked = _knobs[at];
            _knobKind = picked.KnobKind;
            // The knob's name, then the value it turns where the screen shows one, then its actions (the user's ask
            // 2026-12-17). Read after the pick: a later pick speaks instead.
            int pick = ++_knobPickSeq;
            string value = await KnobValueAsync(client, picked);
            if (pick != _knobPickSeq || Gone(client)) return;
            _announcer.AnnounceImmediate(C680GtcRows.KnobWithValue(picked.Label, value));
            return;
        }
        if (C680GtcRows.IsTurn(command))
        {
            // One turn at a time: a key that repeats while a turn runs is the next turn, never one beside it ([C680-55]).
            if (!_turns.Begin(command)) return;
            try
            {
                for (string? turn = command; turn != null;)
                    turn = _turns.Next(await TurnOnce(client, turn));
            }
            finally { _turns.End(); }
            return;
        }
        var selected = _knobs[at];
        _knobKind = selected.KnobKind;
        // Compared on the whole page, the bars included: the radio's STBY row is in the Bars list, never
        // the touchscreen list, and a COM knob turn fell back to the knob's name (2026-12-07).
        var before = _page;
        if (command is "push" or "hold")
        {
            // Said after the push, from the page as it now reads: the knob relabelled by the push ("COM1" to "COM2"),
            // else what it changed ("STBY 124.840"), else the push itself (2026-12-07: the old label was said).
            if (!await Act($"__MSFSBA_GTC.knobAct({Js(selected.KnobKind)}, {Js(command)})", $"{selected.Label}, {command}",
                    speak: false, settleMs: KeySettleMs)) return;
            var now = _knobs.FirstOrDefault(k => k.KnobKind == selected.KnobKind);
            string pushed = now != null && now.Label != selected.Label ? now.Label : C680GtcRows.ChangedAfterTurn(before, _page);
            SayResult(pushed.Length > 0 ? pushed : $"{selected.Label}, {command}");
            return;
        }
    }

    private readonly C680GtcRows.KnobTurns _turns = new();
    private int _knobPickSeq;
    private string _turnValueSaid = "";   // the last value a turn read from the agent (a volume), to tell a change from a stop

    /// <summary>The value a knob turns, as the screen shows it: the map knob's range from the display, any other from the agent ("" with none).</summary>
    private async Task<string> KnobValueAsync(CoherentDisplayClient client, C680GtcRows.GtcRow knob)
        => knob.KnobKind == "map-knob"
            ? (await ReadDisplayNowAsync()).Range
            : await client.InvokeAsync($"__MSFSBA_GTC.knobValue({Js(knob.KnobKind)})");

    /// <summary>
    /// One turn of the selected knob (the map knob for the joystick's four ways), read back once: what it changed on
    /// the page ("STBY 124.855"), else the display's range, else what the agent reads for the knob (a radio volume),
    /// else the knob's name. True when the turn changed something, so a held key turns again; false at a stop, on a
    /// knob that does not do this, or with no answer, which ends a held run ([C680-55]).
    /// </summary>
    private async Task<bool> TurnOnce(CoherentDisplayClient client, string command)
    {
        if (Gone(client) || _knobs.Count == 0) return false;
        int at = Math.Max(0, _knobs.ToList().FindIndex(k => k.KnobKind == _knobKind));
        if (command is "up" or "down" or "left" or "right")
        {
            var map = _knobs.FirstOrDefault(k => k.KnobKind == "map-knob");
            if (map == null) { _announcer.AnnounceImmediate("No map on this page"); return false; }
            at = _knobs.ToList().IndexOf(map);
        }
        var selected = _knobs[at];
        _knobKind = selected.KnobKind;
        // Compared on the whole page, the bars included: the radio's STBY row is in the Bars list, never
        // the touchscreen list, and a COM knob turn fell back to the knob's name (2026-12-07).
        var before = _page;
        // A map knob turn changes the display's range, not the touchscreen page: the range before it, to say the new one.
        bool mapKnob = selected.KnobKind == "map-knob";
        string rangeBefore = mapKnob ? (await ReadDisplayNowAsync()).Range : "";
        if (Gone(client)) return false;
        _actingCount++;
        try
        {
            string r = await client.InvokeAsync($"__MSFSBA_GTC.knobAct({Js(selected.KnobKind)}, {Js(command)})");
            if (Gone(client)) return false;
            if (r == "none")
            {
                _announcer.AnnounceImmediate(command is "inc2" or "dec2" ? $"{selected.Label} has one ring" : $"{selected.Label} does not do that");
                await Reread(client);
                return false;
            }
            if (r.Length == 0) { NoAnswer($"knob {selected.KnobKind} {command}"); return false; }
            // The page can take longer than one settle to show the new value: read again up to TurnReads times.
            // A map knob turn also reads the display's range each time, and says it once it differs from before the turn.
            string said = "", range = "";
            for (int read = 0; read < TurnReads && said.Length == 0; read++)
            {
                await Task.Delay(KeySettleMs);
                if (Gone(client)) return false;
                var rows = await client.ScrapeNowAsync();
                if (Gone(client)) return false;
                ApplyRows(rows);
                said = C680GtcRows.ChangedAfterTurn(before, _page);
                if (said.Length > 0 || !mapKnob) continue;
                range = (await ReadDisplayNowAsync()).Range;
                if (Gone(client)) return false;
                if (range != rangeBefore) said = range;
            }
            bool changed = said.Length > 0;
            // At the scale's end the range stays as it was: said as it stands.
            if (said.Length == 0) said = range;
            if (said.Length == 0)
            {
                said = await client.InvokeAsync($"__MSFSBA_GTC.knobValue({Js(selected.KnobKind)})");
                if (Gone(client)) return false;
                changed = said.Length > 0 && said != _turnValueSaid;
                _turnValueSaid = said;
            }
            if (said.Length == 0) said = selected.Label;
            SayTurn(said);
            return changed;
        }
        finally { _actingCount--; }
    }

    /// <summary>
    /// The context menu of a row marked "(menu)": a flight-plan leg's altitude and speed-and-angle
    /// boxes, read from the page as the menu opens and pressed by the leg's label, never by an index
    /// the list held (C680-8; agreed with the user 2026-12-03).
    /// </summary>
    private async Task ShowRowMenu()
    {
        var client = _client;
        if (client == null) return;
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _rows.Count || !_rows[i].HasMenu) { _announcer.AnnounceImmediate("No menu on this row"); return; }
        string leg = _rows[i].Label;
        var boxes = C680GtcRows.ParseLegBoxes(await client.InvokeAsync($"__MSFSBA_GTC.legBoxes({Js(leg)})"));
        if (Gone(client)) return;
        // A poll during the read can have moved the list: the menu opens on the leg's row as it now stands, or not at all.
        i = _list.SelectedIndex;
        if (i < 0 || i >= _rows.Count || _rows[i].Label != leg) i = _rows.ToList().FindIndex(r => r.Label == leg);
        if (i < 0 || i >= _list.Items.Count) { _announcer.AnnounceImmediate("This leg's boxes are not on the page any more"); return; }
        if (boxes.Count == 0) { _announcer.AnnounceImmediate("This leg's boxes are not on the page any more"); return; }
        var menu = new ContextMenuStrip();
        foreach (var (kind, label, enabled) in boxes)
        {
            var item = new ToolStripMenuItem(label) { Enabled = enabled };
            string k = kind;
            item.Click += async (_, _) => await Act($"__MSFSBA_GTC.legBox({Js(leg)}, {Js(k)})", label);
            menu.Items.Add(item);
        }
        // Disposed after its click has run; the window may be gone by then.
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(() => menu.Dispose())); } catch (InvalidOperationException) { menu.Dispose(); } };
        var r = _list.GetItemRectangle(i);
        menu.Show(_list, new Point(r.Left + 20, r.Bottom));
        // The first item is selected a moment later, so NVDA reads it as the menu opens (see
        // MenuFocusDelayMs); not when the pilot already moved in the menu or closed it.
        await Task.Delay(MenuFocusDelayMs);
        if (menu.IsDisposed || !menu.Visible || menu.Items.Cast<ToolStripItem>().Any(x => x.Selected)) return;
        menu.Items.Cast<ToolStripItem>().FirstOrDefault(x => x.Enabled)?.Select();
    }

    // Search in the list (agreed with the user 2026-12-03): Ctrl+F asks, F3 / Shift+F3 move on.
    private string _findText = "";

    private void AskFind()
    {
        using var dialog = new ValueInputForm("Find in touchscreen", "Text to find", "any text", _announcer,
            s => string.IsNullOrWhiteSpace(s) ? (false, "Type some text to find") : (true, ""));
        if (dialog.ShowDialog(this) != DialogResult.OK || !dialog.IsValidInput) { _list.Focus(); return; }
        _findText = dialog.InputValue.Trim();
        _list.Focus();
        GoToMatch(C680GtcRows.FindRow(Lines(), _findText, -1, forward: true));
    }

    private void FindNext(bool forward)
    {
        if (_findText.Length == 0) { AskFind(); return; }
        GoToMatch(C680GtcRows.FindRow(Lines(), _findText, _list.SelectedIndex, forward));
    }

    /// <summary>Selecting the row is what the screen reader speaks; only a miss is announced.</summary>
    private void GoToMatch(int i)
    {
        if (i < 0) { _announcer.AnnounceImmediate($"{_findText} not found"); return; }
        if (i == _list.SelectedIndex) _announcer.AnnounceImmediate($"Only match: {_list.Items[i]}");
        else _list.SelectedIndex = i;
    }

    private List<string> Lines() => _list.Items.Cast<object>().Select(o => o?.ToString() ?? "").ToList();

    private static string Js(string s) => "'" + s.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
}
