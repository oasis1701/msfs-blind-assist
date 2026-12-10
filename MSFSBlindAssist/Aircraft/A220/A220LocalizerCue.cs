namespace MSFSBlindAssist.Aircraft.A220;

/// <summary>
/// Pure: the A220's "Localizer alive" / "Localizer within one dot" calls, the APPR-arming cue of Synaptic's
/// vectored-ILS procedure (A220-FOT-22-30-012: arm APPR only once the localizer deviation is within one dot).
///
/// Not tied to the final-approach calls' 2,500 ft radio-height window: a vectored intercept is routinely flown at
/// 3,000-4,000 ft above the field, where that window had not opened yet, so the cue came late or never. Instead:
/// airborne, below <see cref="MaxHeightFt"/> radio height, not climbing, a localizer tuned, and the needle seen on
/// the peg first — "alive" means coming OFF the peg, which also keeps a departure (needle centred on the runway
/// heading) from calling it. A needle back on the peg (overshoot through the localizer, or a go-around and new
/// vectors) re-arms both calls; losing the localizer, landing, or climbing above the height limit resets them.
/// Stock CDI is ±127 full scale; one dot is taken as 51 (2.5 dots each side) — unverified against the A220 PFD.
/// </summary>
public sealed class A220LocalizerCue
{
    public const double MaxHeightFt = 6000;
    public const double MaxClimbFpm = 300;
    public const double AliveBelow = 120, PeggedAtOrAbove = 125, OneDot = 51;

    private bool _seenPegged, _aliveCalled, _oneDotCalled;

    /// <summary>One look at the 1 Hz tick; returns the line to speak, or null.</summary>
    public string? Step(bool onGround, bool hasLocalizer, double cdi, double radioHeightFt, double verticalSpeedFpm)
    {
        if (onGround || !hasLocalizer || radioHeightFt > MaxHeightFt) { Reset(); return null; }
        double dev = Math.Abs(cdi);
        if (dev >= PeggedAtOrAbove)
        {
            _seenPegged = true;
            _aliveCalled = _oneDotCalled = false;   // off the localizer again: both calls re-arm
            return null;
        }
        if (verticalSpeedFpm > MaxClimbFpm || !_seenPegged) return null;
        if (!_aliveCalled && dev < AliveBelow)
        {
            _aliveCalled = true;
            if (dev <= OneDot) { _oneDotCalled = true; return "Localizer alive, within one dot"; }
            return "Localizer alive";
        }
        if (_aliveCalled && !_oneDotCalled && dev <= OneDot)
        {
            _oneDotCalled = true;
            return "Localizer within one dot";
        }
        return null;
    }

    public void Reset() => _seenPegged = _aliveCalled = _oneDotCalled = false;
}
