using System.Linq;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// What Shift+1 to Shift+5 say. A speed the PFD's airspeed tape shows is the tape's own, even where the manual has another
/// (Vy 90 on the NG's tape, 88 in the manual); one it does not show is the flight manual's for the weight now. With no tape
/// to read, every speed is the manual's, and the key says so first.
/// </summary>
public static class DA40SpeedWords
{
    /// <summary>The keys that read the tape. Approach (Shift+4) is on no tape, and Shift+6 is the flaps'.</summary>
    public static bool ReadsTheTape(HotkeyAction action)
        => action is HotkeyAction.ReadSpeedGD or HotkeyAction.ReadSpeedS or HotkeyAction.ReadSpeedF or HotkeyAction.ReadSpeedVS;

    public static string Compose(HotkeyAction action, DA40Speeds manual, G1000SpeedTape? tape, double? weightLb)
    {
        string byWeight = weightLb is > 0 ? "" : ", by weight";
        string words = action switch
        {
            HotkeyAction.ReadSpeedGD => FormattableString.Invariant(
                $"Stall {tape?.Bottom("White") ?? manual.VsLanding:0} knots with landing flap, {tape?.Bottom("Green") ?? manual.VsClean:0} clean."),
            HotkeyAction.ReadSpeedS => FormattableString.Invariant(
                $"Manoeuvring {manual.Va.Words(weightLb)} knots{byWeight}. Never exceed {tape?.Speed("VNE") ?? manual.Vne:0}. Maximum structural cruise {tape?.Bottom("Yellow") ?? manual.Vno:0}."),
            HotkeyAction.ReadSpeedF => FormattableString.Invariant($"Best glide {tape?.Speed("Vg") ?? manual.VbestGlide:0} knots."),
            HotkeyAction.ReadSpeedVLS => FormattableString.Invariant(
                $"Approach {manual.Vref.Words(weightLb)} knots{byWeight}. Short field {manual.VrefShortFieldLight:0} to {manual.VrefShortField:0}."),
            HotkeyAction.ReadSpeedVS => Climb(manual, tape, weightLb),
            _ => "",
        };
        return ReadsTheTape(action) && tape == null ? "Speed tape not read. By the manual: " + words : words;
    }

    /// <summary>⚠️ The tape's one Vy marker is not the same speed on both: the NG's 90 is the climb with the flaps up, the
    /// XLS's 67 the climb with take-off flap (panel.xml against each manual). The other one comes from the manual.</summary>
    private static string Climb(DA40Speeds manual, G1000SpeedTape? tape, double? weightLb)
    {
        double? marker = tape?.Speed("Vy");
        double takeoff = (manual.TapeVyIsFlapsUp ? null : marker) ?? manual.VyFlapsTakeoff;
        string clean = manual.TapeVyIsFlapsUp && marker is { } vy
            ? FormattableString.Invariant($"{vy:0}") : manual.VyFlapsUp.Words(weightLb);
        return FormattableString.Invariant(
            $"Rotate {tape?.Speed("Vr") ?? manual.Vr:0} knots. Best rate of climb {takeoff:0} with take-off flap, {clean} clean.");
    }
}

/// <summary>
/// A flight manual speed that goes by the weight: points of kilograms and knots, lightest first. Between two points it is
/// interpolated, as the manual says to; a limit given in <paramref name="Steps"/> holds up to and including its point's
/// weight. Outside the table it is the nearest end's.
/// </summary>
public sealed record DA40SpeedByWeight(bool Steps, params (double Kg, double Knots)[] Points)
{
    private const double KgPerLb = 0.45359237;

    public double At(double weightLb)
    {
        double kg = weightLb * KgPerLb;
        if (kg <= Points[0].Kg) return Points[0].Knots;
        for (int i = 1; i < Points.Length; i++)
        {
            var (below, above) = (Points[i - 1], Points[i]);
            if (kg > above.Kg) continue;
            return Steps ? above.Knots : below.Knots + (above.Knots - below.Knots) * (kg - below.Kg) / (above.Kg - below.Kg);
        }
        return Points[^1].Knots;
    }

    /// <summary>"73", or with the weight not read "66 to 77": never one end passed off as the speed now.</summary>
    public string Words(double? weightLb)
    {
        if (weightLb is > 0) return FormattableString.Invariant($"{Math.Round(At(weightLb.Value), MidpointRounding.AwayFromZero):0}");
        double low = Points.Min(p => p.Knots), high = Points.Max(p => p.Knots);
        return low < high ? FormattableString.Invariant($"{low:0} to {high:0}") : FormattableString.Invariant($"{low:0}");
    }
}
