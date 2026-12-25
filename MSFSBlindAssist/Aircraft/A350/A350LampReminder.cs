namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// A light that is a reminder: said as it comes on and said again while it keeps flashing or stays lit, never netted to one
/// sentence as <see cref="A350LampSpeech"/> nets a flashing light. The ATC message light is the one such light: it flashes
/// until the message in the mailbox is answered, and the owner uses its repeated sentence to know a message still waits
/// (2026-12-21: "the repeated announcement is actually desirable in this case"; the interval is his, "Every 15 seconds").
/// "On" is said at the first batch end after the light comes on, and again at the first batch end that finds it lit once
/// <see cref="RepeatMs"/> have passed since it was last said; "off" once, when it has stayed dark <see cref="OffHoldMs"/>.
/// Between the flashes nothing is said: the light is not off while it flashes. Pure.
/// </summary>
public sealed class A350LampReminder
{
    /// <summary>How long after its last sentence the light is said again, at the next moment it is read lit.</summary>
    public const int RepeatMs = 15000;

    /// <summary>How long the light must stay dark to be off and no longer flashing. Its dark phases, as the once-a-second
    /// read delivers them, were 2.0 to 3.5 s in 107 of them (the owner's flight of 2026-12-20, 98 at 3 s): the 3 s wait of
    /// <see cref="A350LampSpeech.OffHoldMs"/> stood right on them, and a flash was said as "off", then "on".</summary>
    public const int OffHoldMs = 6000;

    private string _name = "";
    private bool _active, _lit, _quietOff;
    private long _darkSince;

    /// <summary>When "on" is next to be said; the light's own turn sets it to that moment, a sentence to RepeatMs later.</summary>
    private long _nextOn;

    /// <summary>The light turned on or off. <paramref name="quiet"/>: this turn itself is not to be said (the pilot's own
    /// press put the light out; a flight just loaded with it lit). A quiet "on" still starts the reminder, one interval on. An "on"
    /// after a quiet off is a new one, said at once: the pilot had dealt with the light, so what lights it is the next message, or
    /// this one still waiting (review of PR 392: a second uplink 3 s after an answer waited for the first one's repeat).</summary>
    public void Turn(string name, bool on, long now, bool quiet = false)
    {
        if (on)
        {
            _name = name;
            if (!_active || (!_lit && _quietOff))
            {
                _active = true;
                _nextOn = quiet ? now + RepeatMs : now;
            }
            _lit = true;
            return;
        }
        if (!_active)
            return;   // an off with no light known (after a reset, or its on was never seen): nothing to end
        _lit = false;
        _darkSince = now;
        _quietOff = quiet;
    }

    /// <summary>The sentence to say now, or null; ask at every batch end.</summary>
    public string? Due(long now)
    {
        if (!_active)
            return null;
        if (!_lit)
        {
            // Dark: a flash until it has stayed dark long enough; a repeat that falls due meanwhile waits for the light to be
            // read lit again, so "on" is never said after the light was put out.
            if (now - _darkSince < OffHoldMs)
                return null;
            _active = false;
            return _quietOff ? null : _name + " off";
        }
        if (now < _nextOn)
            return null;
        _nextOn = now + RepeatMs;
        return _name + " on";
    }

    /// <summary>Forgets the light: nothing is due until it turns on again.</summary>
    public void Reset()
    {
        _active = false;
        _lit = false;
        _quietOff = false;
    }
}
