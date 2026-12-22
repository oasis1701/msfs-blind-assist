using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The ATC mailbox as lines (Input Ctrl+Shift+D, the DCDU's key; also in the A350's window list): the message it shows, line by line
/// and without a colour (<see cref="A350Mailbox.Said"/>, [A350-37]), then its buttons (<see cref="A350Mailbox"/>), from the reading
/// of the system display, which draws it (plan v2-03 Task 5): a system display shown away from its unit says where in the first line. Enter presses a button with the KCCU cursor brought to the mailbox.
/// The arrows that turn a message's pages are no lines of the list: Page Up and Page Down, or Alt with Up or Down, press them
/// (<see cref="PageKeys"/>; the owner, 2026-12-19), as the MFD window's page keys scroll its page, and only inside the message's
/// own page count (<see cref="PageTurn(IReadOnlyList{MfdLine}, bool)"/>; the owner, 2026-12-20). The arrows between messages stay buttons.
/// F5 reads now, Escape closes. A SEND here sends to ATC, as it does for a sighted pilot.
/// </summary>
public sealed class A350MailboxWindow : Form
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Func<A350ScreenReading?> _latest;
    private readonly Func<Task<A350ScreenReading?>> _readNow;
    private readonly Func<string?> _crash, _refused;
    private readonly A350MailboxInput _input;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly DisplayListBox _list;
    private IntPtr _previousWindow;
    private readonly A350ShownCapture _shown = new();
    private readonly HashSet<string> _failures = new();
    private IReadOnlyList<MfdLine> _lines = Array.Empty<MfdLine>();
    private A350ScreenReading? _listed;   // the reading the list shows: what a page key goes by when no fresh one can be made
    private System.Windows.Forms.Timer? _timer;
    private bool _busy, _refreshAgain, _turning;

    /// <param name="latest">The background monitor's latest reading of the system display.</param>
    /// <param name="readNow">A fresh reading of it (F5, after a press).</param>
    /// <param name="crash">The aircraft's crash window's sentence while it shows (<see cref="A350DisplayFeed.Crash"/>): ahead of the rest.</param>
    /// <param name="refused">The display reader's refusal while it refuses the installed A350 (<see cref="A350DisplayFeed.Refused"/>):
    /// said in place of "not available yet".</param>
    public A350MailboxWindow(Func<A350ScreenReading?> latest, Func<Task<A350ScreenReading?>> readNow,
        A350MailboxInput input, ScreenReaderAnnouncer announcer, Func<string?>? crash = null, Func<string?>? refused = null)
    {
        _crash = crash ?? (() => null);
        _refused = refused ?? (() => null);
        _latest = latest;
        _readNow = readNow;
        _input = input;
        _announcer = announcer;

        Text = "A350 ATC mailbox";
        Size = new Size(700, 480);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;

        _list = new DisplayListBox
        {
            Dock = DockStyle.Fill, Font = new Font("Consolas", 11), AccessibleName = "Mailbox",
            AccessibleDescription = "Enter presses the button on the line. Page Up and Page Down turn the message's pages. F5 reads now, Escape closes.",
        };
        _list.SetText("Loading the mailbox...");
        Controls.Add(_list);

        // The first control focused as the window is shown (a Focus() in Load runs before the window is visible and does nothing).
        ActiveControl = _list;

        Load += async (s, e) =>
        {
            await RefreshAsync(false);
            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += async (s2, e2) => await RefreshAsync(false);
            _timer.Start();
        };
    }

    /// <summary>The list that shows the mailbox.</summary>
    internal DisplayListBox DisplayList => _list;

    /// <summary>Shows the window, or brings the open one forward, with focus on the list, as the other display windows do.</summary>
    public void ShowForm() => _previousWindow = A350WindowOpening.Show(this, _previousWindow, _list);

    /// <summary>The mailbox's lines and what the list shows, from the system display's reading: not read yet, unreadable, dark or
    /// shown on no screen, it says so and there is nothing to press; shown away from its unit, the first line says where, with
    /// nothing to press on it. <paramref name="crash"/>, the aircraft's crash window's sentence while it shows, comes before all of it
    /// ([A350-35]): a line with nothing to press on it, or with nothing to press at all, ahead of what the list shows alone. With no
    /// reading, <paramref name="refused"/>, the display reader's refusal while it refuses the A350, stands in place of "not available
    /// yet" (final review I1).</summary>
    internal static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<string> Shown) PageLines(A350ScreenReading? reading, string? crash = null,
        string? refused = null)
    {
        var (lines, shown) = reading is null && refused is not null ? (Array.Empty<MfdLine>(), new[] { refused }) : PageLinesOf(reading);
        return lines.Count == 0 ? (lines, A350DisplayRows.Headed(crash, shown)) : A350DisplayRows.Headed(crash, lines, shown);
    }

    /// <summary>The keys that turn the pages of the message shown, true for the next page: Page Up and Page Down, and Alt with Up
    /// or Down, the keys the app's CDU and MFD windows scroll with. The window lists no button for it (the owner, 2026-12-19).</summary>
    internal static readonly IReadOnlyDictionary<Keys, bool> PageKeys = new Dictionary<Keys, bool>
    {
        [Keys.PageUp] = false, [Keys.PageDown] = true, [Keys.Alt | Keys.Up] = false, [Keys.Alt | Keys.Down] = true,
    };

    /// <summary>What a page key says once its arrow is pressed, the MFD window's words for its own page keys.</summary>
    internal static string PageSaid(bool down) => down ? "Next page" : "Previous page";

    /// <summary>What a page key says when the mailbox draws no page arrow (it is empty), when the message shown has one page (it
    /// draws no page count) or when the mailbox cannot be read.</summary>
    internal const string NoPages = "No pages to scroll";

    /// <summary>Where a page key clicks, in the system display's own coordinates: the mailbox's own arrow for the next page
    /// (<paramref name="down"/>) or the previous one, as <see cref="A350Mailbox.Read"/> found it. Null when the mailbox draws none
    /// or there is no mailbox to read (not read yet, unreadable, dark, on no screen).</summary>
    internal static (float X, float Y)? PageArrow(A350ScreenReading? reading, bool down)
    {
        if (reading is not { Failed: false, Dark: false, Shown: { Capture.Ok: true } shown }) return null;
        return A350Mailbox.PageArrow(A350Mailbox.Read(shown.Capture), down) is { } arrow ? (arrow.ClickX, arrow.ClickY) : null;
    }

    /// <summary>What a page key says on the last page of the message shown, and on its first: nothing is pressed.</summary>
    internal const string LastPage = "Last page", FirstPage = "First page";

    /// <summary>What a page key does on the mailbox as read: the click on its arrow for the next page (<paramref name="down"/>) or
    /// the previous one, or the words it says in place of a click. With no mailbox to read (not read yet, unreadable, dark, on no
    /// screen), <see cref="NoPages"/>.</summary>
    internal static ((float X, float Y)? Click, string? Refused) PageTurn(A350ScreenReading? reading, bool down) =>
        reading is { Failed: false, Dark: false, Shown: { Capture.Ok: true } shown } ? PageTurn(A350Mailbox.Read(shown.Capture), down) : (null, NoPages);

    /// <summary>The same on the mailbox's lines (<see cref="A350Mailbox.Read"/>'s). A page key turns only inside the message, by the
    /// display's own page count (<see cref="A350Mailbox.PageCount"/>): the aircraft draws both arrows with every message and takes
    /// a click past the last page (the owner's flight of 2026-12-20: "PGE 3/2" over an empty page), so an arrow drawn is no page to
    /// turn to. No arrow or no count drawn (an empty mailbox, a message of one page): <see cref="NoPages"/>. On the last page the
    /// next-page key says <see cref="LastPage"/>, on the first the previous-page key <see cref="FirstPage"/>, and neither presses
    /// anything; a count already past its end ("PGE 3/2") still turns back.</summary>
    internal static ((float X, float Y)? Click, string? Refused) PageTurn(IReadOnlyList<MfdLine> lines, bool down)
    {
        if (A350Mailbox.PageArrow(lines, down) is not { } arrow || A350Mailbox.PageCount(lines) is not { } count) return (null, NoPages);
        if (down ? count.Page >= count.Pages : count.Page <= 1) return (null, down ? LastPage : FirstPage);
        return ((arrow.ClickX, arrow.ClickY), null);
    }

    private static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<string> Shown) PageLinesOf(A350ScreenReading? reading)
    {
        if (reading == null)
            return (Array.Empty<MfdLine>(), new[] { Aircraft.IniBuildsA350Definition.NotAvailableYet });
        // A reading that could not be made, or whose draw failed, is no read of the mailbox: never "empty" (fix round 1).
        if (reading.Failed || reading.Shown is { Capture.Ok: false })
            return (Array.Empty<MfdLine>(), new[] { A350ScreenReading.Unreadable });
        if (reading.Dark)
            return (Array.Empty<MfdLine>(), new[] { Aircraft.IniBuildsA350Definition.DarkScreen });
        if (reading.Shown == null)
            return (Array.Empty<MfdLine>(), new[] { Aircraft.IniBuildsA350Definition.NoDisplayWords(reading) ?? A350ScreenReading.NotShown });
        // The page arrows are no lines of the window: its page keys press them (PageKeys, PageArrow).
        var lines = A350Mailbox.Read(reading.Shown.Capture).Where(l => !A350Mailbox.IsPageArrow(l)).ToList();
        // Each line as the pilot hears it, with no colour ([A350-37]); the lines keep the reader's own text and their click points.
        var shown = lines.Count == 0 ? new List<string> { "The mailbox is empty." } : lines.Select(A350Mailbox.Said).ToList();
        if (reading.Said is { } where)
        {
            lines.Insert(0, new MfdLine("text", where, -1, -1));
            shown.Insert(0, where);
        }
        return (lines, shown);
    }

    private async Task RefreshAsync(bool now)
    {
        if (IsDisposed) return;
        if (_busy)
        {
            _refreshAgain = true;
            return;
        }
        _busy = true;
        try
        {
            var reading = now ? await _readNow() : null;
            if (reading is { Failed: false } && reading.Shown is not { Capture.Ok: false }) _shown.Fresh(_latest()?.Shown?.Capture);
            else
            {
                reading = _latest();
                if (_shown.Superseded(reading?.Shown?.Capture)) return;
            }
            if (IsDisposed) return;
            (_lines, var shown) = PageLines(reading, _crash(), reading == null ? _refused() : null);
            _listed = reading;
            _list.SetLines(shown);
        }
        catch (Exception ex)
        {
            // Best-effort: the last good read stays; each distinct failure once a window, so a report can name it.
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "Mailbox window refresh: " + ex);
        }
        finally
        {
            _busy = false;
            if (_refreshAgain && !IsDisposed)
            {
                _refreshAgain = false;
                _ = RefreshAsync(false);
            }
        }
    }

    /// <summary>What Enter says when the mailbox no longer shows the message the list does: nothing is pressed.</summary>
    internal const string MessageChanged = "The message changed: nothing was pressed";

    /// <summary>Enter on a line: its button, pressed only while the mailbox still shows the message the list does, asked of the very
    /// reading the click goes by (<see cref="A350Mailbox.ButtonNow"/>; review of PR 392). The list is up to a second old, and a message
    /// that arrives meanwhile draws its own answers at the same places.</summary>
    private async Task ActivateAsync()
    {
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _lines.Count) return;
        var line = _lines[i];
        if (line.ClickX < 0)
        {
            _announcer.AnnounceImmediate("Nothing to press on this line");
            return;
        }
        var listed = LinesOf(_listed);
        await PressAsync(now => A350Mailbox.ButtonNow(listed, line, LinesOf(now)) is { } button ? (button.ClickX, button.ClickY) : null, null);
    }

    /// <summary>The mailbox's lines as a reading has them; none without a mailbox to read.</summary>
    private static IReadOnlyList<MfdLine> LinesOf(A350ScreenReading? reading) =>
        reading?.Shown is { Capture.Ok: true } shown ? A350Mailbox.Read(shown.Capture) : Array.Empty<MfdLine>();

    /// <summary>A page key (<see cref="PageKeys"/>): presses the mailbox's own arrow for the next or the previous page of the
    /// message shown and says "Next page" or "Previous page" once the click is made, as the MFD window's page keys do. It turns
    /// only inside the message (<see cref="PageTurn(IReadOnlyList{MfdLine}, bool)"/>): with no page to turn to it says so and
    /// presses nothing. A key pressed while a turn is still running does nothing.</summary>
    private async Task PageAsync(bool down)
    {
        if (_turning) return;
        _turning = true;
        try
        {
            var (click, refused) = PageTurn(await NowOrListedAsync(), down);
            if (IsDisposed) return;
            if (click is not { } arrow)
            {
                _announcer.AnnounceImmediate(refused ?? NoPages);
                return;
            }
            await PressAsync(_ => arrow, PageSaid(down));
        }
        finally { _turning = false; }
    }

    /// <summary>The mailbox as it is now, for a page key: the page count the list shows is up to a second old, and a key pressed
    /// before the list has followed the last turn would count from the page before it and turn past the end. With no fresh
    /// reading to be had, the one the list shows.</summary>
    private async Task<A350ScreenReading?> NowOrListedAsync()
    {
        try
        {
            if (await _readNow() is { Failed: false } now && now.Shown is not { Capture.Ok: false }) return now;
        }
        catch (Exception ex)
        {
            if (_failures.Add(ex.Message)) Utils.Logging.Log.Warn("A350Display", "Mailbox window page key: " + ex);
        }
        return _listed;
    }

    /// <summary>Clicks a point of the mailbox with the KCCU cursor brought to it, then reads the mailbox again. A press while one
    /// runs does nothing; a click that cannot be made says why, another message shown (<paramref name="place"/> finds nothing) and
    /// another window at the KCCU [A350-54] too. <paramref name="said"/> is spoken once the click is made.</summary>
    private async Task PressAsync(Func<A350ScreenReading, (float X, float Y)?> place, string? said)
    {
        switch (await _input.PressAsync(place))
        {
            case MfdAction.Busy:
                return;
            case MfdAction.Changed:
                _announcer.AnnounceImmediate(MessageChanged);
                await RefreshAsync(true);
                return;
            case MfdAction.Unreachable or MfdAction.Dark or MfdAction.NotShown or MfdAction.HeldElsewhere:
                _announcer.AnnounceImmediate(_input.LastRefusal ?? A350DisplayClicker.UnreachableSaid);
                return;
        }
        if (said != null) _announcer.Announce(said);
        await Wait(600);
        await RefreshAsync(true);
    }

    /// <summary>The wait between a press and the read after it; tests replace it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, Task> Wait { get; set; } = Task.Delay;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (PageKeys.TryGetValue(keyData, out bool down))
        {
            _ = PageAsync(down);
            return true;
        }
        switch (keyData)
        {
            case Keys.F5: _ = RefreshAsync(true); return true;
            case Keys.Escape: Close(); return true;
            case Keys.Enter when ActiveControl == _list: _ = ActivateAsync(); return true;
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
