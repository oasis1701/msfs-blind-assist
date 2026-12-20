namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// When to tell the pilot the yaw damper has the rudder on the ground ([C680-50]). The vendor's yaw-damper servo
/// (SovereignMfdPlugins.js, package 1.0.7) writes AXIS_RUDDER_SET every frame while the YD is on, with no ground
/// gate, so the pilot's rudder barely steers the nosewheel (measured 2026-12-07: 1 degree from 1 to 16 kt with the
/// YD on, 130 degrees in 19 s with it off; C680-FINDINGS/steering-options.md). Engaging the AP turns the YD on, and the
/// AP button leaves it on.
///
/// Due once when, with the YD on and on the ground, the aircraft rolls (<see cref="RollKnots"/> or more) or touches
/// down; re-armed when the YD goes off, the aircraft is airborne, or it slows below <see cref="StopKnots"/>: at most
/// one line per roll and one per landing. Speech only: BA never switches the YD. Pure, fed by the caller.
/// </summary>
public sealed class C680YawDamperGround
{
    /// <summary>A roll: the ground speed at or above which the line is due.</summary>
    public const double RollKnots = 3;

    /// <summary>Stopped: below this the line re-arms, so the next roll says it again.</summary>
    public const double StopKnots = 1;

    /// <summary>What is said.</summary>
    public const string Line = "Yaw damper on, rudder won't steer";

    private bool _armed = true;
    private bool? _lastOnGround;

    /// <summary>One sample of the three readings: true when the line is due now (once, until re-armed).</summary>
    public bool Feed(bool yawDamperOn, bool onGround, double groundSpeedKnots)
    {
        bool touchdown = onGround && _lastOnGround == false;
        _lastOnGround = onGround;
        if (!yawDamperOn || !onGround || groundSpeedKnots < StopKnots)
        {
            _armed = true;
            return false;
        }
        if (!_armed || !(groundSpeedKnots >= RollKnots || touchdown)) return false;
        _armed = false;
        return true;
    }

    /// <summary>Forgets the last sample (an aircraft switch): armed, with no touchdown edge until a sample in the air.</summary>
    public void Reset()
    {
        _armed = true;
        _lastOnGround = null;
    }
}
