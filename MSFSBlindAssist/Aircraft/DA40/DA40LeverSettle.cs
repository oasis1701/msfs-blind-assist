namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// One lever's call-out (DA40X-13): its words where it comes to rest, never on the way.
///
/// Built from what already speaks a moving value on this aircraft. From the shared trim call-out: the
/// first value is a silent baseline, words that have not changed say nothing, a lever resting on a
/// rounding boundary does not flip between two numbers, and a value MSFSBA set and spoke is waited for
/// (<c>NoteElevatorTrimAnnounced</c>). From the DA40's radios and altimeters: every movement restarts
/// the settle, and a lever back where the pilot last heard it drops what was waiting. Pure and clocked
/// by the caller, so the suite drives it.
/// </summary>
internal sealed class DA40LeverSettle(Func<double, string> words)
{
    /// <summary>
    /// How still the lever must be. FAST-SAMPLED: the levers ride per-var SIM_FRAME subscriptions
    /// (DA40S-2), so what it has to outlast is not a sample but the gap between two steps of a held key:
    /// a few tens of milliseconds, 3 percent a step (Windows repeats at about 30 a second). Ten of
    /// those, for a sim that stutters; a tap is still answered within a third of a second. The same
    /// figure as the autopilot's knobs (<c>ApSettleMs</c>).
    /// </summary>
    public const int SettleMs = 300;

    /// <summary>
    /// How long a value MSFSBA set has to arrive before the lever is taken to be somewhere else. The
    /// write lands within a few frames and is delivered in the next; a second allows for a stutter.
    /// </summary>
    public const int OwnWriteGraceMs = 1000;

    /// <summary>The least movement, in percent, that is one: under the smallest mixture key's 1 percent.</summary>
    public const double LeastMove = 0.5;

    /// <summary>
    /// The least movement, and how still, while the aircraft walks the lever itself (Set Best Mixture).
    /// ⚠️ The walk goes at (50 - the air/fuel sum) / 6 percent a second: 0.17 at its slowest from the rich
    /// side, where 49 ends it, and slowing towards nothing from the lean side, where 50 does. Judged by
    /// <see cref="LeastMove"/> and <see cref="SettleMs"/> it would read as still, and be spoken, again and
    /// again on the way. This is reached only when the walk is over in all but name, or stuck at a stop;
    /// its end is the flag (<see cref="Walking"/>), and the lever then settles as any other.
    /// </summary>
    public const double LeastWalk = 0.02;
    /// <inheritdoc cref="LeastWalk"/>
    public const int WalkSettleMs = 2000;

    /// <summary>Whether the aircraft is moving the lever itself.</summary>
    public bool Walking { get; set; }

    private double? _heard;
    private double? _pending;
    private double _movedTo;
    private DateTime _movedAt;
    private double? _target;
    private DateTime _targetUntil;

    /// <summary>Whether a call is waiting (the caller's timer runs while one is).</summary>
    public bool HasPending => _pending is not null;

    /// <summary>A delivered value.</summary>
    public void Observe(double value, DateTime now)
    {
        if (_heard is not double heard) { _heard = value; return; }

        if (_target is double target && Math.Abs(value - target) < LeastMove) _target = null;

        if (Math.Abs(value - heard) < LeastMove || words(value) == words(heard))
        {
            _pending = null;
            return;
        }

        if (_pending is null || Math.Abs(value - _movedTo) >= (Walking ? LeastWalk : LeastMove))
        {
            _movedTo = value;
            _movedAt = now;
        }
        _pending = value;
    }

    /// <summary>The words to say now, once; null while the lever moves or there is nothing new.</summary>
    public string? Due(DateTime now)
    {
        if (_pending is not double value) return null;
        if (_target is not null && now < _targetUntil) return null;
        if ((now - _movedAt).TotalMilliseconds < (Walking ? WalkSettleMs : SettleMs)) return null;
        Adopt(value);
        return words(value);
    }

    /// <summary>
    /// MSFSBA set the lever to <paramref name="value"/>, and the pilot has been told. Anything else that
    /// is delivered first waits for the value to arrive, at most <see cref="OwnWriteGraceMs"/>.
    /// </summary>
    public void Said(double value, DateTime now)
    {
        Adopt(value);
        _target = value;
        _targetUntil = now.AddMilliseconds(OwnWriteGraceMs);
    }

    /// <summary>Takes a value as the one last heard, unspoken: something else is speaking for the lever.</summary>
    public void Adopt(double value)
    {
        _heard = value;
        _pending = null;
        _target = null;
    }

    /// <summary>Takes what is waiting as heard, unspoken.</summary>
    public void AdoptPending()
    {
        if (_pending is double value) Adopt(value);
    }

    /// <summary>Forgets everything: the next value is a silent baseline again (an aircraft switch).</summary>
    public void Reset()
    {
        _heard = null;
        _pending = null;
        _target = null;
        Walking = false;
    }
}
