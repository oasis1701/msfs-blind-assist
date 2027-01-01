using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Hands an aircraft's take-off-roll speed calls (<see cref="IAircraftDefinition.TakeoffRollSpeedCalls"/>)
/// to <see cref="TakeoffAssistManager"/>, in ONE place so every path that configures the manager
/// applies the same answer.
///
/// ⚠️ Applied for the CURRENT aircraft on every aircraft switch and every Settings save (DA40S-12).
/// The manager is app-wide, so a profile not taken back costs the next aircraft its calls, and
/// saving Settings rebuilds the manager with the defaults.
/// </summary>
public static class TakeoffRollCallouts
{
    public readonly record struct Profile(double? LowKts, string LowPhrase, double? HighKts, string HighPhrase);

    /// <summary>The airliner pair, which every aircraft without a profile keeps.</summary>
    public static readonly Profile Default = new(80.0, "80 knots", 100.0, "100 knots");

    public static Profile For(IAircraftDefinition? aircraft) => aircraft?.TakeoffRollSpeedCalls ?? Default;

    public static void Apply(TakeoffAssistManager? manager, IAircraftDefinition? aircraft)
    {
        if (manager == null) return;
        var p = For(aircraft);
        manager.ConfigureSpeedCallouts(p.LowKts, p.LowPhrase, p.HighKts, p.HighPhrase);
    }
}
