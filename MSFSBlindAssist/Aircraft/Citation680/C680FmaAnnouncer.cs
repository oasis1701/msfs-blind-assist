using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Decides when a change of the C680 FMA is heard, as the Fenix FMA announcer does ([FNX-42]): a pure
/// state machine with the clock passed in. It compares <see cref="C680FmaReading"/>, the FMA as the
/// pilot would hear it. The first reading after a start, after the FMA was unreadable, or from a new
/// agent session (a reconnect or a panel reload re-installs the agent) is the silent baseline; a
/// change is spoken once the reading it changed to has held <see cref="SettleMs"/>, so changes that
/// land together are one line and a mode that flickers through another says only where it settled;
/// a change that reverts inside the settle says nothing; a muted announcer keeps tracking and speaks
/// nothing. Its state changes only on the monitor's UI-thread timer, its one writer; <see cref="Current"/> and
/// <see cref="EchoedSince"/> are also read from the cue gate's thread (a held line's recompose), each one volatile
/// reference to an immutable value.
/// </summary>
internal sealed class C680FmaAnnouncer
{
    public const long SettleMs = 300;

    private readonly FenixChannelSettle<C680FmaReading> _settle = new(SettleMs);
    // Read off the UI thread through Current (C680FmaMonitor.HeldSince): volatile, a record replaced whole, never mutated.
    private volatile C680FmaReading? _baseline;
    private string _session = "";

    /// <summary>What the pilot last heard, or the baseline: the readable row's state. Safe from another thread.</summary>
    public C680FmaReading? Current => _baseline;

    /// <summary>The text to speak now, or null. <paramref name="reading"/> null means the FMA could not be read.</summary>
    public string? Sample(C680FmaReading? reading, string session, long nowMs, bool muted)
    {
        if (reading is null) { Forget(); return null; }
        if (_baseline is not null && session != _session) Forget();

        if (_baseline is null)
        {
            _baseline = reading;
            _session = session;
            return null;
        }

        if (reading.Equals(_baseline))
        {
            _settle.Clear();
            return null;
        }

        if (!_settle.Held(reading, nowMs)) return null;

        _pressed.RemoveAll(p => nowMs - p.atMs > PressEchoMs);
        string? text = C680FmaSpeech.Change(_baseline, reading, _pressed.Select(p => p.label).ToList(), out var used,
            _pressed.Where(p => p.turnedOn).Select(p => p.label).ToList(), out var echoed);
        _pressed.RemoveAll(p => used.Contains(p.label));   // an echo is consumed once, like MainForm's UI-set echo
        if (echoed.Count > 0 || _echoed.Length > 0)
            _echoed = _echoed.Where(e => nowMs - e.atMs <= EchoMemoryMs).Concat(echoed.Select(p => (p, nowMs))).ToArray();
        _baseline = reading;
        return muted ? null : text;
    }

    /// <summary>How long a part a press echo took is remembered for the lines held meanwhile: longer than any flare and rollout.</summary>
    public const long EchoMemoryMs = 120_000;

    // The parts press echoes took, with when: replaced whole, never changed in place, since a held line reads it from
    // the cue gate's thread (EchoedSince).
    private volatile (string part, long atMs)[] _echoed = Array.Empty<(string, long)>();

    /// <summary>
    /// The parts press echoes have taken since <paramref name="sinceMs"/>: what the buttons the pilot pressed said in
    /// that time. A line held through the flare leaves them out when it is put together at release, so a press during
    /// the hold is said once. Safe from another thread: it reads one reference.
    /// </summary>
    public IReadOnlyList<string> EchoedSince(long sinceMs)
        => _echoed.Where(e => e.atMs >= sinceMs).Select(e => e.part).ToList();

    /// <summary>How long a window press's echo is held back, as MainForm's UI-set echo window (UiSetEchoSuppressMs).</summary>
    public const long PressEchoMs = 3000;

    // One entry per pressed mode: two presses before the FMA settles each leave out their own echo.
    private readonly List<(string label, long atMs, bool turnedOn)> _pressed = new();

    /// <summary>
    /// A mode button was pressed in the Ctrl+P window, whose name now reads its new state ("HDG: On"): the next
    /// change inside <see cref="PressEchoMs"/> leaves out the part that only repeats that mode by the button's
    /// name, so the press is confirmed once (CORE-7). A second press of the same mode refreshes its entry.
    /// <paramref name="turnedOn"/>: the press turned the mode on, so the button's name reads the FMA's words for it
    /// and those are left out too (<see cref="C680ModeButtons.EchoParts"/>).
    /// </summary>
    public void NotePress(string label, long nowMs, bool turnedOn = false)
    {
        _pressed.RemoveAll(p => p.label == label);
        _pressed.Add((label, nowMs, turnedOn));
    }

    /// <summary>
    /// The press of <paramref name="label"/> was never read by the screen reader after all (the Ctrl+P window closed
    /// before its button showed the new state): the FMA line says that mode in full again.
    /// </summary>
    public void ForgetPress(string label) => _pressed.RemoveAll(p => p.label == label);

    private void Forget()
    {
        _baseline = null;
        _settle.Clear();
    }
}
