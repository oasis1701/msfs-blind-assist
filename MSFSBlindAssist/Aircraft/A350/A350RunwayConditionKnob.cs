using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The RWY COND / BRAKING ACTION knob behind the three panel rows (<see cref="A350RunwayCondition"/>): pull, the combo's steps, push.
/// It never assumes a send landed. What the combo holds and what is said come only from readings of the knob's menu on the E/WD
/// (<see cref="A350RunwayConditionMenu"/>), the app's own sends and a pull, turn or push made in the cockpit alike:
/// <list type="bullet">
/// <item>the combo is empty unless the last reading shows the menu open with one selected row; then it holds the six codes and stands
/// on that row (on the pilot's pick while its clicks are not read back);</item>
/// <item>a step is one click; a jump of several items is as many clicks, one after another; a later pick only moves the item the
/// clicks walk to, so two picks can never run into each other;</item>
/// <item>everything the knob is sent goes out through one pump, never closer than <see cref="A350RunwayCondition.ClickGapMs"/>;</item>
/// <item>a pull or a push waits until a reading made since the send before it was followed: a pull right after a push goes out once the
/// E/WD was read after the push, a push right after a step once the step was read, so the code said is one the menu showed;</item>
/// <item>a step that did not land puts the combo back on the item the aircraft holds, said once; no click is sent to make up for it;</item>
/// <item>one reading may be torn: it spans two frames ([A350-2], <see cref="A350StableValue{T}"/>), with the title, a row's
/// words or the whole display missing. Only what a torn one cannot make up is taken from one reading: the menu open with one whole
/// cyan row, and the menu closed when a push was just sent. Anything else (closed, dark, no selected row) is taken when the next
/// reading agrees; until then nothing is said, the combo stays as it was and no waiting press is let go;</item>
/// <item>a code is said as taken only when the menu was read open on it until it was read closed: once the E/WD went dark,
/// could not be read or showed no selected row, the code read before is forgotten.</item>
/// </list>
/// It has no poll of its own: <see cref="Follow"/> is called when a display tick has read the E/WD, and <c>read</c> gives that
/// reading only when it was made after the last send (null until then). A send no reading follows within
/// <see cref="ReadWaitMs"/> is given up as "could not be read". All of it runs on the UI thread, as every send must (SIM-20).
/// </summary>
public sealed class A350RunwayConditionKnob : IDisposable
{
    /// <summary>How long a send waits for a reading of the E/WD made after it (a display tick is about 0.5 to 1.2 s, and a reading
    /// counts 0.6 s after the send at the earliest), as the ISIS STD check waits.</summary>
    public const int ReadWaitMs = 6000;

    private enum Press { Pull, Push }

    private readonly Action<string> _send;
    private readonly Func<A350RunwayConditionMenu?> _read;
    private readonly Func<int, Task> _delay;
    private readonly Action<string, bool> _say;
    private readonly Action _comboChanged;

    /// <summary>The last reading taken; null: none since the flight loaded, so the next one is the baseline and says nothing.</summary>
    private A350RunwayConditionMenu? _shown;
    /// <summary>The last reading followed since the last send, taken or not: a reading not to be trusted alone is
    /// taken when this one, the reading before it, agrees with it.</summary>
    private A350RunwayConditionMenu? _last;
    /// <summary>The last code read from the menu since it was last read closed: what a push takes.</summary>
    private int? _held;
    /// <summary>Where the highlight stands once every click sent has landed; null while no open menu is read.</summary>
    private int? _expected;
    /// <summary>The item the pilot picked, until a reading shows where its clicks came to.</summary>
    private int? _target;
    /// <summary>Something was sent that no reading has followed yet.</summary>
    private bool _unread;
    private bool _owedPull, _owedStep;
    /// <summary>A push was sent and its result is not read yet: its own "pressed" line, said when no code can be.</summary>
    private string? _owedPush;
    private readonly List<(Press Kind, string? Pressed)> _waiting = new();
    private bool _pumping, _disposed;
    private int _sendNumber;

    /// <param name="send">Sends one calculator string to the aircraft, and marks the E/WD as pressed for <paramref name="read"/>.</param>
    /// <param name="read">The menu in the E/WD's latest reading made after the last send; null while there is none; a menu
    /// <see cref="A350RunwayMenuState.NotRead"/> when nothing reads the E/WD at all. One reading is one instance, however often
    /// it is asked for, and each new reading a new one: the knob tells a second reading from the first by it.</param>
    /// <param name="delay">A wait (a test's clock).</param>
    /// <param name="say">Speaks one line, queued. Its flag is true for the answer to a press or a pick made from the app's rows,
    /// which is always said, and false for a call-out of what was done to the knob in the cockpit, which its Ctrl+M row mutes
    /// (<see cref="A350RunwayCondition.MuteKey"/>).</param>
    /// <param name="comboChanged">The combo's items or its item changed otherwise than by the pilot's own pick: fill it again.</param>
    public A350RunwayConditionKnob(Action<string> send, Func<A350RunwayConditionMenu?> read, Func<int, Task> delay,
        Action<string, bool> say, Action comboChanged)
    {
        _send = send;
        _read = read;
        _delay = delay;
        _say = say;
        _comboChanged = comboChanged;
    }

    private int? ShownCode => _shown is { State: A350RunwayMenuState.Open, Code: int code } ? code : null;

    /// <summary>The combo's items now: the six codes while the menu is read open with a selected row, else none.</summary>
    public IReadOnlyList<KeyValuePair<double, string>> Items => ShownCode is null ? A350RunwayCondition.NoItems : A350RunwayCondition.MenuItems;

    /// <summary>The code the combo stands on: the pilot's pick while its clicks are not read back, else the row the menu shows
    /// selected; null with the combo empty.</summary>
    public int? Selected => ShownCode is null ? null : _target ?? ShownCode;

    /// <summary>The pull row was pressed.</summary>
    public void Pull() => Queue(Press.Pull, null);

    /// <summary>The push row was pressed; <paramref name="pressedLine"/> confirms it where no code can be said.</summary>
    public void Push(string pressedLine) => Queue(Press.Push, pressedLine);

    private void Queue(Press kind, string? pressed)
    {
        if (_disposed) return;
        // The cockpit's knob cannot be pulled twice without a push between, nor pushed twice: a press of the kind last in line
        // (still waiting, or sent and not read back yet) is that press again. A second PULL would go into the menu the first opened.
        Press? last = _waiting.Count > 0 ? _waiting[^1].Kind : _owedPull ? Press.Pull : _owedPush != null ? Press.Push : null;
        if (last == kind) return;
        _waiting.Add((kind, pressed));
        Pump();
    }

    /// <summary>The pilot picked <paramref name="code"/> in the combo: one click for the item next to the one standing, as many
    /// clicks as items for a jump.</summary>
    public void Pick(int code)
    {
        if (_disposed || ShownCode is null || !A350RunwayCondition.Codes.ContainsKey(code)) return;
        // A push is on its way: the menu is closing, a click now would land in no menu. The combo is put back.
        if (_owedPush != null || _waiting.Any(w => w.Kind == Press.Push))
        {
            _comboChanged();
            return;
        }
        _target = code;
        Pump();
    }

    /// <summary>A display tick read the E/WD: follow its menu.</summary>
    public void Follow()
    {
        if (_disposed) return;
        if (_target is int target && target != _expected) return;   // clicks are still going out
        // No reading since the last send; or the one already followed, which a tick that could not read the E/WD hands on again.
        if (_read() is not { } menu || ReferenceEquals(menu, _last)) return;
        var before = _last;
        _last = menu;
        if (TakenFromOneReading(menu) || (before is not null && before.State == menu.State && before.Code == menu.Code))
            Apply(menu);
    }

    /// <summary>What a torn reading cannot make up, so one reading is enough: the menu open with one whole cyan row,
    /// and the menu closed when a push was just sent (the push explains it). A reading with the title missing reads closed, one with a
    /// row's words missing reads open with no selected row, one with nothing reads dark: those wait for the next reading.</summary>
    private bool TakenFromOneReading(A350RunwayConditionMenu menu) =>
        menu is { State: A350RunwayMenuState.Open, Code: not null }
        || (menu.State == A350RunwayMenuState.Closed && _owedPush != null);

    /// <summary>A flight was loaded: nothing read before counts, nothing waiting is sent.</summary>
    public void Reset()
    {
        int? stood = Selected;
        _shown = _last = null;
        _held = _expected = _target = null;
        _owedPull = _owedStep = _unread = false;
        _owedPush = null;
        _waiting.Clear();
        _sendNumber++;
        if (stood != null) _comboChanged();
    }

    /// <summary>The clicks and presses still to send are abandoned: never sent late, never in a burst.</summary>
    public void Dispose()
    {
        _disposed = true;
        _waiting.Clear();
        _target = null;
    }

    private void Pump() => _ = PumpAsync();

    /// <summary>The one sender: each send, then the gap, so no two are ever closer. Started on the UI thread, where each await
    /// resumes, so nothing is ever sent from a pool thread ([SIM-20]).</summary>
    private async Task PumpAsync()
    {
        if (_pumping || _disposed) return;
        _pumping = true;
        try
        {
            while (Next() is { } rpn)
            {
                Send(rpn);
                await _delay(A350RunwayCondition.ClickGapMs);
            }
        }
        catch (Exception ex)
        {
            Utils.Logging.Log.Warn("A350", $"runway condition knob: {ex.Message}");
        }
        finally
        {
            _pumping = false;
        }
    }

    /// <summary>What to send now: a click while the highlight is not on the pick; else the press that waits, once a reading has
    /// followed everything sent.</summary>
    private string? Next()
    {
        if (_disposed) return null;
        if (_target is int target && _expected is int at && target != at)
        {
            bool towardDry = target > at;
            _expected = at + (towardDry ? 1 : -1);
            _owedStep = true;
            return towardDry ? A350RunwayCondition.TowardDryEvent : A350RunwayCondition.TowardIceEvent;
        }
        if (_unread || _waiting.Count == 0) return null;
        var (kind, pressed) = _waiting[0];
        _waiting.RemoveAt(0);
        if (kind == Press.Pull)
        {
            _owedPull = true;
            return A350RunwayCondition.PullEvent;
        }
        _owedPush = pressed ?? "";
        return A350RunwayCondition.PushEvent;
    }

    private void Send(string rpn)
    {
        _unread = true;
        _last = null;   // a reading from before this send agrees with none made after it
        int number = ++_sendNumber;
        _send(rpn);
        _ = GiveUpAsync(number);
        // Nothing reads the E/WD at all (the display reader is not running): said now, no reading will come.
        if (_read() is { State: A350RunwayMenuState.NotRead } none) Apply(none);
    }

    private async Task GiveUpAsync(int number)
    {
        await _delay(ReadWaitMs);
        if (_disposed || number != _sendNumber || !_unread) return;
        Apply(new A350RunwayConditionMenu(A350RunwayMenuState.NotRead));
    }

    /// <summary>A reading made after everything sent and taken (<see cref="Follow"/>), or the lack of one: what the combo holds
    /// now, and what is owed a word.</summary>
    private void Apply(A350RunwayConditionMenu menu)
    {
        bool first = _shown is null, wasClosed = _shown is { State: A350RunwayMenuState.Closed };
        int? stood = Selected, expected = _expected;
        bool pull = _owedPull, step = _owedStep;
        string? push = _owedPush;
        // The answer to a press or a pick made from the app's rows; with none owed, what was done to the knob in the cockpit.
        bool own = pull || step || push != null;
        _owedPull = _owedStep = _unread = false;
        _owedPush = null;
        _shown = menu;
        _target = null;
        _expected = null;
        string? line;
        switch (menu.State)
        {
            case A350RunwayMenuState.Open when menu.Code is int code:
                line = push != null ? A350RunwayCondition.DidNotClose
                    : pull ? A350RunwayCondition.OpenOn(code)
                    : step ? (code != expected ? A350RunwayCondition.Shows(code) : null)   // a step that landed: the reader said the item
                    : first ? null
                    : _held is null ? A350RunwayCondition.OpenOn(code)                     // pulled in the cockpit
                    : code != _held ? A350RunwayCondition.Shows(code) : null;              // turned in the cockpit
                _held = _expected = code;
                break;
            case A350RunwayMenuState.Open:
                line = push != null ? A350RunwayCondition.DidNotClose
                    : pull || step || wasClosed ? A350RunwayCondition.NoSelectedRow : null;
                _held = null;   // the row is no longer read: what it was before is no code to say when the menu closes
                break;
            case A350RunwayMenuState.Closed:
                line = pull ? A350RunwayCondition.DidNotOpen
                    : step ? A350RunwayCondition.ClosedUnread            // closed before the step was read: its code is not known
                    : _held is int held ? A350RunwayCondition.Taken(held)   // pushed, here or in the cockpit
                    : push;
                _held = null;
                break;
            case A350RunwayMenuState.Dark:
                line = pull || step ? A350RunwayCondition.EwdDark : push;
                _held = null;
                break;
            default:
                line = pull || step ? A350RunwayCondition.EwdNotRead : push;
                _held = null;
                break;
        }
        if (Selected != stood) _comboChanged();
        if (!string.IsNullOrEmpty(line)) _say(line, own);
        Pump();   // a press that waited for this reading
    }
}
