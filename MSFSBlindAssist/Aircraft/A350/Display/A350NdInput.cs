using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Operates a side's ND as the sighted pilot does: the KCCU's ND key brings the side's cursor to it [A350-4], then the Coherent
/// mouse route clicks or drags in the display unit that shows the ND (2.0.0: a unit hosts whichever screen it is given, so the unit
/// is asked of the display service's reading, never assumed). A point is the ND's own; it reaches the unit's view as
/// <see cref="A350UnitClick.ToView"/> maps it from the reading that says where the ND is shown, and a drag maps both its ends
/// through one reading. A dark ND, a starting unit and an ND shown on no screen take nothing and say why (<see cref="Said"/>).
/// Never writes the sim's memory [A350-1].
/// </summary>
public sealed class A350NdInput
{
    /// <summary>The wait after a click before typing (the release and the click come 120 ms after it), and how long a drag takes.</summary>
    private const int ClickLandsMs = 250, DragStepMs = 40, DragSteps = 8;
    /// <summary>How long the MFD takes to show the page a KCCU key opened before the ND is typed into.</summary>
    private const int PageLandsMs = 600;
    /// <summary>The wait between an entry's ENTER and the ESC that lets its box go [A350-18]: the aircraft checks an entry 0.15 s
    /// after ENTER and only then takes it, and an ESC before that empties the box unentered.</summary>
    private const int EntryCheckedMs = 600;

    /// <summary>What a unit view's page answers to a click or drag: "ok" when sent; "moved" when its unit instrument has another guid
    /// (the sim rebuilt the view); anything else is a view that did not take it.</summary>
    private const string Ok = "ok";

    private readonly A350MfdInput _kccu;
    private readonly Func<int, CancellationToken, Task> _delay;
    private readonly Func<A350Screen, Task<A350ScreenReading?>> _read;
    private readonly Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> _viewsOf;
    private readonly Func<A350UnitView, float, float, CancellationToken, Task<string>> _click;
    private readonly Func<A350UnitView, float, float, float, float, CancellationToken, Task<string>> _drag;
    private IReadOnlyDictionary<A350Unit, A350UnitView>? _views;
    private readonly A350KccuUser _user;
    private volatile bool _unreachableLogged;
    private readonly Func<bool>? _aircraftGone;

    private bool Gone => _aircraftGone?.Invoke() == true;

    /// <summary>What the last refused action said (a dark ND, a starting unit, an ND shown nowhere), else null: for a window to
    /// speak when an action answers <see cref="MfdAction.Unreachable"/>.</summary>
    public string? Said { get; private set; }

    /// <param name="displays">The display service that says where each ND is shown, asked at each action (it is not there
    /// before the aircraft's displays start); without it nothing can be clicked.</param>
    /// <param name="turn">The turn at the KCCU, shared with the MFD's and the mailbox's inputs [A350-54]; null for an input alone.</param>
    /// <param name="aircraftGone">Whether another aircraft has taken this one's place: an action under way then clicks nothing and
    /// presses none of its remaining keys [A350-59]; a key held down is still let go.</param>
    /// <param name="taken">Whether the aircraft has taken a side's key (<see cref="A350MfdInput"/>'s).</param>
    public A350NdInput(Action<string> send, Func<A350DisplayService?>? displays = null, A350KccuTurn? turn = null, Func<bool>? aircraftGone = null,
        Func<int, string, CancellationToken, Task<bool?>>? taken = null)
        : this(send, Task.Delay, async screen =>
        {
            var service = displays?.Invoke();
            if (service == null) return null;
            return await service.ReadAsync(screen).ConfigureAwait(false) is { Count: > 0 } readings ? readings[0] : null;
        }, null, null, null, turn, aircraftGone, taken) { }

    internal A350NdInput(Action<string> send, Func<int, CancellationToken, Task> delay, Func<A350Screen, Task<A350ScreenReading?>> read,
        Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>>? views,
        Func<A350UnitView, float, float, CancellationToken, Task<string>>? click,
        Func<A350UnitView, float, float, float, float, CancellationToken, Task<string>>? drag, A350KccuTurn? turn = null,
        Func<bool>? aircraftGone = null, Func<int, string, CancellationToken, Task<bool?>>? taken = null)
    {
        _user = new A350KccuUser(turn, "ND");
        _aircraftGone = aircraftGone;
        // Every key of the ND goes out here: none is pressed in the next aircraft, which may be an A350 too, while one held down (a
        // write of 1, its 0 owed) is still let go.
        _kccu = new A350MfdInput(rpn => { if (!Gone || rpn.StartsWith("0 ", StringComparison.Ordinal)) send(rpn); },
            delay, (_, _, _, _) => Task.FromResult(true), taken: taken == null ? null : async (side, key, ct) => Gone ? null : await taken(side, key, ct).ConfigureAwait(false));
        _delay = delay;
        _read = read;
        // The clicks' one search, in its turn at the views (A350UnitViews.Gate): never while the crash window's poll holds a view's
        // socket. It never throws: a debugger that does not answer, or answers no JSON list of pages, finds nothing.
        _viewsOf = views ?? A350UnitViews.FindLiveAsync;
        _click = click ?? ((view, x, y, ct) => A350UnitViews.InTurnAsync(c => CoherentEvalClient.EvalAsync(view.Title, A350UnitClick.ClickJs(view.Guid, x, y), c), ct));
        _drag = drag ?? ((view, x0, y0, x1, y1, ct) => A350UnitViews.InTurnAsync(c =>
            CoherentEvalClient.EvalAsync(view.Title, A350UnitClick.DragJs(view.Guid, x0, y0, x1, y1), c), ct));
    }

    private static A350Screen ScreenOf(int side) => side == 0 ? A350Screen.CaptainNd : A350Screen.FirstOfficerNd;

    private void NoteUnreachable(string why)
    {
        if (_unreachableLogged) return;
        _unreachableLogged = true;
        Log.Warn("A350Display", "ND input: " + why);
    }

    /// <summary>Where a side's ND is shown now and the view of the unit that shows it; null when it can take nothing, with
    /// <see cref="Said"/> set for a dark ND, a starting unit or an ND shown nowhere. <paramref name="freshViews"/> finds the views
    /// again first (the sim rebuilt them).</summary>
    private async Task<(A350ShownDisplay Shown, A350UnitView View)?> LocateAsync(int side, bool freshViews, CancellationToken ct)
    {
        Said = null;
        var reading = await A350DisplayClicker.ReadForPressAsync(_read, ScreenOf(side)).ConfigureAwait(false);
        if (reading == null) return null;
        if (reading.Shown is not { } shown || reading.Dark)
        {
            Said = reading.Dark ? IniBuildsA350Definition.DarkScreen : reading.Said ?? A350ScreenReading.NotShown;
            return null;
        }
        if (freshViews) _views = null;
        _views ??= await _viewsOf(ct).ConfigureAwait(false);
        if (_views == null)
        {
            NoteUnreachable("the six display unit views were not found over the Coherent debugger");
            return null;
        }
        if (!_views.TryGetValue(shown.Unit, out var view)) return null;
        return (shown, view);
    }

    /// <summary>Sends to the unit that shows a side's ND, the points mapped from one reading. A page that does not take it ('moved':
    /// the sim rebuilt the view, or the ND moved to another unit) has the views found and the ND read again, once, and the whole
    /// send made again from that reading; then it gives up.</summary>
    private async Task<bool> SendAsync(int side, (A350ShownDisplay Shown, A350UnitView View) at,
        Func<A350ShownDisplay, A350UnitView, Task<string>> send, CancellationToken ct)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0)
            {
                if (await LocateAsync(side, freshViews: true, ct).ConfigureAwait(false) is not { } again) return false;
                at = again;
            }
            if (Gone) return false;
            if (await send(at.Shown, at.View).ConfigureAwait(false) == Ok)
            {
                _unreachableLogged = false;
                return true;
            }
        }
        NoteUnreachable("the ND's unit view did not take the mouse");
        return false;
    }

    /// <summary>Whether an action is running: a key pressed meanwhile would land among its keys.</summary>
    public bool Busy => _user.Acting;

    /// <summary>What to say in place of a press while another window has the KCCU [A350-54], null while none has.</summary>
    public string? HeldElsewhere => _user.HeldElsewhere;

    /// <summary>Keeps the KCCU for a run of several actions, until disposed (<see cref="A350KccuUser.Hold"/>); null while it cannot be had.</summary>
    public IDisposable? Hold() => _user.Hold();

    /// <summary>Why an action cannot begin, with <see cref="Said"/> set while another window has the KCCU; null when it has begun.</summary>
    private MfdAction? Begin()
    {
        var busy = _user.Begin();
        if (busy == MfdAction.HeldElsewhere) Said = HeldElsewhere;
        return busy;
    }

    /// <summary>Presses a side's KCCU key.</summary>
    public void Press(int side, string key) => _kccu.Press(side, key);

    /// <summary>Presses keys, each once the aircraft has taken the one before [A350-67].</summary>
    public Task<bool> PressInTurnAsync(int side, IReadOnlyList<string> keys, CancellationToken ct = default) => _kccu.PressInTurnAsync(side, keys, ct);

    /// <summary>Clicks a point of a side's ND and, given a text, types it on the KCCU, presses ENTER and then ESC (which lets the
    /// box go [A350-18]); a text with a character no key types is refused before anything is clicked, and a second action while
    /// one runs is Busy. An ND that is dark, starting, shown nowhere or unread takes nothing: Unreachable, with <see cref="Said"/>.</summary>
    public async Task<MfdAction> ActAsync(int side, float x, float y, string? typed, CancellationToken ct = default)
    {
        if (Begin() is { } busy) return busy;
        try
        {
            IReadOnlyList<string>? keys = null;
            if (!string.IsNullOrEmpty(typed) && (keys = A350Kccu.KeysFor(typed)) == null) return MfdAction.NoKey;
            // Where the ND is shown is asked before any key is pressed: a dark ND takes nothing.
            if (await LocateAsync(side, freshViews: false, ct).ConfigureAwait(false) is not { } at) return MfdAction.Unreachable;
            // The MFD takes every KCCU key wherever the cursor is, into its active field (live 2026-11-03, 1.2.8: a BTV exit's "900"
            // and ENTER set the decision height to 900). Its F-PLN page has no field to take them: the side's MFD goes there first.
            if (keys != null)
            {
                _kccu.Press(side, "FPLAN");
                await _delay(PageLandsMs, ct).ConfigureAwait(false);
            }
            await _kccu.MoveCursorAsync(side, "ND", ct).ConfigureAwait(false);
            if (!await SendAsync(side, at, (shown, view) =>
                {
                    var (vx, vy) = A350UnitClick.ToView(shown, view, x, y);
                    return _click(view, vx, vy, ct);
                }, ct).ConfigureAwait(false))
            {
                Log.Debug("A350Display", FormattableString.Invariant($"ND {side + 1}: click {x:0},{y:0} did not reach it"));
                return MfdAction.Unreachable;
            }
            await _delay(ClickLandsMs, ct).ConfigureAwait(false);
            if (keys != null)
            {
                bool all = await _kccu.TypeAsync(side, typed!, ct).ConfigureAwait(false);
                if (all) _kccu.Press(side, "ENTER");
                await ReleaseEntryAsync(side, ct).ConfigureAwait(false);
                if (!all)
                {
                    Said = A350MfdInput.KeysNotTakenSaid;
                    return MfdAction.Unreachable;
                }
            }
            Log.Debug("A350Display", FormattableString.Invariant($"ND {side + 1}: click {x:0},{y:0}") + (keys != null ? ", typed " + typed : ""));
            return MfdAction.Done;
        }
        finally { _user.End(); }
    }

    /// <summary>Lets a side's ND text box go after its ENTER: an ND text box keeps the focus after ENTER, and a text box in focus
    /// switches the side's MFD mouse off, so every MFD click is then dropped. The KCCU's ESC lets it go, only while the side's cursor
    /// is still on the ND and not before the aircraft has checked the entry [A350-18]. For an ENTER sent with <see cref="Press"/>
    /// too (Clear BTV's).</summary>
    public async Task ReleaseEntryAsync(int side, CancellationToken ct = default)
    {
        await _delay(EntryCheckedMs, ct).ConfigureAwait(false);
        _kccu.Press(side, "ESC");
    }

    /// <summary>Drags a side's map from one point of its ND to another: in PLAN it stays there, in NAV and ARC it re-centres on the
    /// aircraft as it is let go, as the guide says. Both ends go through one reading of where the ND is shown.</summary>
    public async Task<MfdAction> DragAsync(int side, float x0, float y0, float x1, float y1, CancellationToken ct = default)
    {
        if (Begin() is { } busy) return busy;
        try
        {
            if (await LocateAsync(side, freshViews: false, ct).ConfigureAwait(false) is not { } at) return MfdAction.Unreachable;
            await _kccu.MoveCursorAsync(side, "ND", ct).ConfigureAwait(false);
            if (!await SendAsync(side, at, (shown, view) =>
                {
                    var (vx0, vy0) = A350UnitClick.ToView(shown, view, x0, y0);
                    var (vx1, vy1) = A350UnitClick.ToView(shown, view, x1, y1);
                    return _drag(view, vx0, vy0, vx1, vy1, ct);
                }, ct).ConfigureAwait(false)) return MfdAction.Unreachable;
            await _delay(DragStepMs * (DragSteps + 2), ct).ConfigureAwait(false);
            Log.Debug("A350Display", FormattableString.Invariant($"ND {side + 1}: drag {x0:0},{y0:0} to {x1:0},{y1:0}"));
            return MfdAction.Done;
        }
        finally { _user.End(); }
    }
}
