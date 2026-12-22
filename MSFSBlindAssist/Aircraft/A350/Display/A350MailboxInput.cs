using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Presses the mailbox's buttons as the sighted pilot does: the captain's KCCU MAILBOX key brings the cursor to it (INI_CPT_CURSOR_SCREEN
/// 3, [A350-4]'s rule for this screen too), then the Coherent mouse route clicks in the view of the display unit that shows the system
/// display, which draws the mailbox (<see cref="A350DisplayClicker"/>; plan v2-03 Task 5). A point is in the system display's own
/// coordinates (<see cref="A350Mailbox"/>). Never writes the sim's memory [A350-1].
/// </summary>
public sealed class A350MailboxInput
{
    private const int CaptainSide = 0, ClickLandsMs = 250;

    private readonly A350MfdInput _kccu;
    private readonly Func<int, CancellationToken, Task> _delay;
    private readonly A350DisplayClicker _clicker;
    private readonly A350KccuUser _user;

    /// <param name="read">A fresh reading of a screen (the display service's), null when none could be made.</param>
    /// <param name="turn">The turn at the KCCU, shared with the ND's and the MFD's inputs [A350-54]; null for an input alone.</param>
    public A350MailboxInput(Action<string> send, Func<A350Screen, Task<A350ScreenReading?>> read, A350KccuTurn? turn = null)
        : this(send, Task.Delay, read, (view, x, y) => A350UnitClick.SendAsync(view, x, y), A350UnitViews.FindLiveAsync, turn) { }

    /// <summary>The input on its parts (tests replace them, and the waits).</summary>
    internal A350MailboxInput(Action<string> send, Func<int, CancellationToken, Task> delay, Func<A350Screen, Task<A350ScreenReading?>> read,
        Func<A350UnitView, float, float, Task<string>> click, Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> views,
        A350KccuTurn? turn = null)
    {
        _user = new A350KccuUser(turn, "mailbox");
        _kccu = new A350MfdInput(send, delay, (_, _, _, _) => Task.FromResult(true));
        _delay = delay;
        _clicker = new A350DisplayClicker("mailbox", read, click, views);
    }

    /// <summary>Whether a press is running.</summary>
    public bool Busy => _user.Acting;

    /// <summary>What to say in place of a press while another window has the KCCU [A350-54], null while none has.</summary>
    public string? HeldElsewhere => _user.HeldElsewhere;

    /// <summary>The words the last refused press left for the window to say, null after one that went through.</summary>
    public string? LastRefusal { get; private set; }

    /// <summary>Clicks a point of the system display with the cursor on the mailbox; a second press while one runs is Busy. Nothing
    /// is pressed, not even the cursor key, while the system display is dark, on no screen or its unit not on.</summary>
    public Task<MfdAction> ActAsync(float x, float y, CancellationToken ct = default) => PressAsync(_ => (x, y), ct);

    /// <summary>The same for a button whose place is asked of the reading the click goes by, and of the one before the cursor key:
    /// null from <paramref name="place"/>, the mailbox showing another message, presses nothing (<see cref="MfdAction.Changed"/>).</summary>
    public async Task<MfdAction> PressAsync(Func<A350ScreenReading, (float X, float Y)?> place, CancellationToken ct = default)
    {
        if (_user.Begin() is { } busy)
        {
            if (busy == MfdAction.HeldElsewhere) LastRefusal = _user.HeldElsewhere;
            return busy;
        }
        try
        {
            LastRefusal = null;
            var planned = await _clicker.ReadAsync(A350Screen.SystemDisplay).ConfigureAwait(false);
            if (_clicker.Refusal(planned) is { } no)
            {
                LastRefusal = no.Said;
                return no.Action;
            }
            if (place(planned!) is not var (x, y))
            {
                Log.Debug("A350Display", "Mailbox: another message is shown: nothing pressed");
                return MfdAction.Changed;
            }
            await _kccu.MoveCursorAsync(CaptainSide, "MAILBOX", ct).ConfigureAwait(false);
            var (action, said) = await _clicker.ClickAsync(planned!, place, ct).ConfigureAwait(false);
            if (action != MfdAction.Done)
            {
                Log.Debug("A350Display", FormattableString.Invariant($"Mailbox: click {x:0},{y:0} not made: {action}"));
                LastRefusal = said;
                return action;
            }
            await _delay(ClickLandsMs, ct).ConfigureAwait(false);
            Log.Debug("A350Display", FormattableString.Invariant($"Mailbox: click {x:0},{y:0}"));
            return MfdAction.Done;
        }
        finally { _user.End(); }
    }
}
