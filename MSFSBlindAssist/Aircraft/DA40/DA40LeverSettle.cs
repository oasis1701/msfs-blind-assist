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
    /// <summary>How still the lever must be: over the 1 Hz batch that feeds it (DA40S-2).</summary>
    public const int SettleMs = 1100;

    /// <summary>How long a value MSFSBA set has to arrive before the lever is taken to be somewhere else.</summary>
    public const int OwnWriteGraceMs = 3000;

    /// <summary>The least movement, in percent, that is one: under the smallest mixture key's 1 percent.</summary>
    public const double LeastMove = 0.5;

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

        if (_pending is null || Math.Abs(value - _movedTo) >= LeastMove)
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
        if ((now - _movedAt).TotalMilliseconds < SettleMs) return null;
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
    }
}
