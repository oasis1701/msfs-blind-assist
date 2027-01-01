namespace MSFSBlindAssist.Services;

/// <summary>
/// Ends the hand fly mode that takeoff assist started at liftoff once the autopilot flies: its pitch and bank callouts went
/// on through the whole climb (flown 2026-12-23, A350). Only the mode takeoff assist started: one the pilot turned on is the
/// pilot's to turn off. An aircraft that cannot say whether its autopilot is on (null) never ends it. A change of aircraft
/// leaves the mode on, and it stays takeoff assist's: the new aircraft's autopilot then ends it.
/// </summary>
public sealed class HandFlyAutoEnd
{
    /// <summary>Readings in a row that must say engaged: a press the aircraft refuses can read engaged for one.</summary>
    internal const int Needed = 2;

    private bool _ours;
    private int _engaged;

    /// <summary>Takeoff assist has just turned hand fly mode on.</summary>
    public void Started()
    {
        _ours = true;
        _engaged = 0;
    }

    /// <summary>Hand fly mode was turned off, by whoever: told as it happens, since the pilot can turn their own on again before
    /// the next <see cref="Update"/>, which then never saw it off.</summary>
    public void Stopped() => _ours = false;

    /// <summary>Asked once a second. True once, when the mode should be turned off now.</summary>
    public bool Update(bool handFlyActive, Func<bool?> autopilotFlying)
    {
        if (!_ours) return false;
        if (!handFlyActive)
        {
            Stopped();   // the next one on is not ours
            return false;
        }
        _engaged = autopilotFlying() == true ? _engaged + 1 : 0;
        if (_engaged < Needed) return false;
        _ours = false;
        return true;
    }
}
