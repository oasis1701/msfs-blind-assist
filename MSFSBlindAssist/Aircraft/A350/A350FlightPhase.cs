namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The FMS's flight phase, said as it changes and shown in the main window's title, as the FlyByWire A320 and A380 do theirs, in their
/// words (the owner, 2026-11-21). <c>INI_flight_phase</c> runs 1 preflight, 2 takeoff, 3 climb, 4 cruise, 5 descent, 6 approach and 9 go-around; leaving preflight needs SRS on the roll, so a take-off
/// without it stays in preflight for the whole flight (2026-10-30: no pause at T/D, no ACTIVATE APPR, the take-off's F speed kept),
/// which the missing "Entering Takeoff phase" now tells. Not the warning computer's phase (<c>INI_EWD_FLIGHT_PHASE</c>, 1 to 13),
/// which no display shows. Pure.
/// </summary>
internal static class A350FlightPhase
{
    /// <summary>The FMS's phase variable, the First Officer's own input (<c>A350StateEvaluator.FmsPhase</c>).</summary>
    public const string Var = "INI_flight_phase";

    /// <summary>The call-out's own Ctrl+M row.</summary>
    public const string MuteKey = "A350_FMS_FLIGHT_PHASE", MuteLabel = "FMS flight phase call-out";

    /// <summary>A phase's name, the FlyByWire aircraft's; null for a value the FMS was never seen on.</summary>
    public static string? Name(double value) => (int)Math.Round(value) switch
    {
        1 => "Preflight",
        2 => "Takeoff",
        3 => "Climb",
        4 => "Cruise",
        5 => "Descent",
        6 => "Approach",
        9 => "Go Around",
        _ => null,
    };

    public static string Said(string name) => $"Entering {name} phase";
}
