namespace MSFSBlindAssist.Services;

/// <summary>
/// What a ground state taken from a flight (<see cref="GroundStateGate"/>) changes against the last one taken ([SIM-22]). The
/// state a flight begins with is no landing, but guidance still running from the flight before must follow it all the same: the
/// pause menu's Restart can put an aircraft that has landed back into the air with its exit guidance on, and one on the approach
/// onto the runway with visual guidance on.
/// </summary>
internal readonly record struct GroundStateChange(bool OnGround, bool WasOnGround, bool FlightBegins)
{
    /// <summary>On the ground and not before, by a landing or as a flight begins: visual guidance ends, and so does the wait
    /// for a lift-off to be confirmed.</summary>
    public bool NowOnGround => OnGround && !WasOnGround;

    /// <summary>In the air and not before, by a take-off or as a flight begins: takeoff assist hands over.</summary>
    public bool NowAirborne => !OnGround && WasOnGround;

    /// <summary>A landing itself, for the landing rate.</summary>
    public bool TouchedDown => NowOnGround && !FlightBegins;

    /// <summary>Exit guidance is checked for its end. A flight that begins in the air has no exit to roll out to, whatever the
    /// last one was doing (it can have been left just after a touch-and-go).</summary>
    public bool ChecksExitGuidance => NowAirborne || (FlightBegins && !OnGround);
}
