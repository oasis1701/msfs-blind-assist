using System;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// Whether the aircraft is, right now, turning the way the steering tone points: the pilot is doing what
/// guidance asked, so the off-route check has nothing to say until the turn is over (RTE-50).
///
/// <para>A turn takes room. Coming round from a stand that faces away from the route puts the aircraft
/// behind the route's start with its nose still the wrong way, and a corner of 160 degrees puts it a turning
/// circle's width beside the new line: by position alone both read as having left the route.</para>
///
/// <para>One turn, never more than <see cref="MaxTurnDeg"/>: a point inside the aircraft's own turning circle
/// keeps the tone on the same side for ever, and only a new route ends that.</para>
/// </summary>
public sealed class TurnTowardRoute
{
    // Below this the tone is close to centred and there is no turn left to wait for.
    private const double MinToneErrorDeg = 30.0;

    // An A380 at 8 kt on a 50 m radius turns at 4.7 degrees a second; following a bend or a wandering
    // nose stays under 2.
    private const double MinYawRateDegPerSec = 2.0;

    // The longest turn a route asks for is a half circle; the rest is the overshoot of a tight corner.
    private const double MaxTurnDeg = 270.0;

    private int _side;            // which way the nose is turning, 0 when it is not
    private double _turnedDeg;    // how far it has turned that way
    private double _lastHeadingDeg;

    /// <summary>Asked once a position frame.</summary>
    /// <param name="toneErrorDeg">The smoothed heading error the tone is made from: positive to the right.</param>
    /// <param name="yawRateDegPerSec">How fast the nose is moving: positive to the right.</param>
    /// <param name="headingDeg">The aircraft's heading, to measure how far this turn has gone.</param>
    public bool IsUnderWay(double toneErrorDeg, double yawRateDegPerSec, double headingDeg)
    {
        // The turn is the nose's own, whatever the tone does meanwhile: circling a point off the circle's
        // centre brings the tone near the middle once a lap, and that starts no new turn.
        int side = Math.Abs(yawRateDegPerSec) >= MinYawRateDegPerSec ? Math.Sign(yawRateDegPerSec) : 0;
        if (side == 0 || side != _side)
            _turnedDeg = 0.0;
        else
            _turnedDeg += Math.Abs(Math.IEEERemainder(headingDeg - _lastHeadingDeg, 360.0));
        _side = side;
        _lastHeadingDeg = headingDeg;

        return side != 0
               && side == Math.Sign(toneErrorDeg)
               && Math.Abs(toneErrorDeg) >= MinToneErrorDeg
               && _turnedDeg <= MaxTurnDeg;
    }

    /// <summary>A loaded route, or no route: the next turn is measured from nothing. Not asked for a recalculated route: the nose is
    /// still in the turn it was in.</summary>
    public void Reset()
    {
        _side = 0;
        _turnedDeg = 0.0;
    }
}
