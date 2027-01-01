namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Whose turn it is at the KCCUs [A350-54]: the ND, the MFD and the mailbox window each have an input of their own, and all three move
/// the same cursor and type on the same keys. One turn is shared by the three (the aircraft definition's): while one of them holds it
/// the others press nothing and say whose it is (review of PR 392: a page key pressed in the MFD window while the ND window armed a BTV
/// exit put the MFD on PERF, and the exit's digits and ENTER went into its active field). One turn for both pilots' KCCUs: a second
/// one would only let a pilot work the other side during those seconds, and the mailbox has the captain's alone.
/// </summary>
public sealed class A350KccuTurn
{
    private readonly object _lock = new();
    private A350KccuUser? _holder;
    private int _depth;

    /// <summary>Takes the turn, or keeps it for the one that has it already; false while another has it.</summary>
    internal bool TryTake(A350KccuUser user)
    {
        lock (_lock)
        {
            if (_holder != null && _holder != user) return false;
            _holder = user;
            _depth++;
            return true;
        }
    }

    /// <summary>Gives one <see cref="TryTake"/> back.</summary>
    internal void Release(A350KccuUser user)
    {
        lock (_lock)
        {
            if (_holder != user) return;
            if (--_depth == 0) _holder = null;
        }
    }

    /// <summary>The window that has the turn when it is not <paramref name="asking"/>'s, else null.</summary>
    internal string? OtherThan(A350KccuUser asking)
    {
        lock (_lock) return _holder != null && _holder != asking ? _holder.Window : null;
    }
}

/// <summary>One window's input at the KCCUs: one action at a time, and none while another window has the turn
/// (<see cref="A350KccuTurn"/>).</summary>
internal sealed class A350KccuUser
{
    private readonly A350KccuTurn _turn;
    private int _acting;

    /// <param name="turn">The turn shared with the other windows' inputs; null for an input alone (tests).</param>
    /// <param name="window">What the pilot calls the window, for the others' refusal ("ND", "MFD", "mailbox").</param>
    public A350KccuUser(A350KccuTurn? turn, string window)
    {
        _turn = turn ?? new A350KccuTurn();
        Window = window;
    }

    public string Window { get; }

    /// <summary>Whether an action of this input is running.</summary>
    public bool Acting => Volatile.Read(ref _acting) == 1;

    /// <summary>What a window says when it can press nothing because another one has the KCCU, null while none has.</summary>
    public string? HeldElsewhere => _turn.OtherThan(this) is { } window ? Said(window) : null;

    internal static string Said(string window) => $"The {window} window is still using the KCCU: try again when it is done";

    /// <summary>Begins an action: null when it may go on (then <see cref="End"/> it), <see cref="MfdAction.Busy"/> while one of this
    /// input's runs, <see cref="MfdAction.HeldElsewhere"/> while another window has the KCCU.</summary>
    public MfdAction? Begin()
    {
        if (Interlocked.Exchange(ref _acting, 1) == 1) return MfdAction.Busy;
        if (_turn.TryTake(this)) return null;
        Volatile.Write(ref _acting, 0);
        return MfdAction.HeldElsewhere;
    }

    public void End()
    {
        _turn.Release(this);
        Volatile.Write(ref _acting, 0);
    }

    /// <summary>Keeps the KCCU for a run of several actions, the waits between them too, until what it returns is disposed; null while an
    /// action runs or another window has it. This input's own actions go on in it: the window holds its other keys back itself.</summary>
    public IDisposable? Hold() => !Acting && _turn.TryTake(this) ? new Held(this) : null;

    private sealed class Held : IDisposable
    {
        private A350KccuUser? _user;

        public Held(A350KccuUser user) => _user = user;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _user, null) is { } user) user._turn.Release(user);
        }
    }
}
