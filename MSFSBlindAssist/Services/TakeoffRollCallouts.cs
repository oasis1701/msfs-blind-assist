using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.DA40;

namespace MSFSBlindAssist.Services;

/// <summary>
/// The two take-off-roll speed calls an aircraft gets, decided in ONE place so every path
/// that configures <see cref="TakeoffAssistManager"/> applies the same answer.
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

    /// <summary>
    /// The DA40 rotates at 67 KIAS (XLS 59), so 80 and 100 land after it is flying — two
    /// announcements during the busiest ten seconds of the flight, neither marking anything.
    /// One call at Vr is what a light single wants.
    /// </summary>
    public static Profile For(IAircraftDefinition? aircraft) => aircraft switch
    {
        CowsDA40Definition da40 => new Profile(DA40Speeds.For(da40.Variant).Vr, "Rotate", null, string.Empty),
        _ => Default,
    };

    public static void Apply(TakeoffAssistManager? manager, IAircraftDefinition? aircraft)
    {
        if (manager == null) return;
        var p = For(aircraft);
        manager.ConfigureSpeedCallouts(p.LowKts, p.LowPhrase, p.HighKts, p.HighPhrase);
    }
}
