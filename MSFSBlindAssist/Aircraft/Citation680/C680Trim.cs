using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The trims in the EIS TRIM gauge's terms ([C680-49]): the stabilizer in degrees with its NU / ND side ("3.4 nose up";
/// the gauge writes nose up as minus, "-3.4"), the aileron and rudder in percent, and on the ground "takeoff band"
/// while a trim sits in the band the gauge paints green. Pure.
/// <para>
/// The stops are flight_model.cfg's <c>elevator_trim_up_limit</c> 6.9 and <c>elevator_trim_down_limit</c> 1.2. The bands
/// are the vendor's (SovereignMfdPlugins.js, package 1.0.7, read 2026-12-07): <c>horizontalTrimTakeoff</c> is
/// <c>elevator_trim_angle</c> (ELEVATOR TRIM POSITION, degrees, nose up positive) from 2 to 5.1; <c>aileronTrimOk</c>
/// |AILERON TRIM PCT| &lt;= 29.8; <c>rudderTrimOk</c> |RUDDER TRIM PCT| &lt; 33. The sim exposes none of them, so they
/// are listed with the package gaps in docs/citation680.md, to recheck on every Skyward update.
/// </para>
/// </summary>
internal static class C680Trim
{
    internal const double NoseUpStopDeg = 6.9;
    internal const double NoseDownStopDeg = 1.2;
    internal const double StabilizerBandMinDeg = 2.0;
    internal const double StabilizerBandMaxDeg = 5.1;
    internal const double AileronBandPercent = 29.8;
    internal const double RudderBandPercent = 33;
    internal const string BandWords = "takeoff band";

    /// <summary>Raw ELEVATOR_TRIM_SET units per degree: 16384 is the nose-up stop.</summary>
    internal const double SetUnitsPerDegree = 16384 / NoseUpStopDeg;

    internal static bool StabilizerInBand(double degrees) => degrees >= StabilizerBandMinDeg && degrees <= StabilizerBandMaxDeg;
    internal static bool AileronInBand(double percent) => Math.Abs(percent) <= AileronBandPercent;
    internal static bool RudderInBand(double percent) => Math.Abs(percent) < RudderBandPercent;

    /// <summary>The stabilizer in tenths, as the gauge shows it: "3.4 nose up", "0.8 nose down", "0.0" at zero.</summary>
    internal static double StabilizerTenths(double degrees) => Math.Round(degrees, 1, MidpointRounding.AwayFromZero);

    internal static string StabilizerWords(double degrees, bool onGround)
    {
        double tenths = StabilizerTenths(degrees);
        string words = tenths == 0
            ? "0.0"
            : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(tenths):F1} nose {(tenths > 0 ? "up" : "down")}");
        return WithBand(words, onGround && StabilizerInBand(degrees));
    }

    internal static string WithBand(string words, bool inBand) => inBand ? words + ", " + BandWords : words;

    /// <summary>The colour word the gauge paints a pointer outside its band on the ground (the vendor's caution colour).</summary>
    internal const string OutOfBandWords = "amber";

    /// <summary>On the ground: "takeoff band" inside the band, "amber" outside it (the gauge paints the pointer amber); airborne, nothing.</summary>
    internal static string WithGroundBand(string words, bool onGround, bool inBand)
        => !onGround ? words : inBand ? words + ", " + BandWords : words + ", " + OutOfBandWords;

    /// <summary>A percent trim as its panel row writes it (F1, never "-0.0").</summary>
    internal static string PercentWords(double percent)
    {
        string text = percent.ToString("F1", CultureInfo.InvariantCulture);
        return text == "-0.0" ? "0.0" : text;
    }

    /// <summary>
    /// The Alt+E TRIM row from the strip's own values (elevator_trim_angle degrees nose up positive, aileron and rudder
    /// percent): "TRIM: stabilizer 4.0 nose up, takeoff band; aileron 0.0, takeoff band; rudder 0.0, takeoff band".
    /// The stabilizer is worded as its call-out, never the gauge's signed "-4.0" (minus is nose up there).
    /// </summary>
    internal static string EisRow(double stabilizerDeg, double aileronPercent, double rudderPercent, bool onGround)
    {
        double tenths = StabilizerTenths(stabilizerDeg);
        string stab = tenths == 0 ? "0.0" : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(tenths):F1} nose {(tenths > 0 ? "up" : "down")}");
        return "TRIM: stabilizer " + WithGroundBand(stab, onGround, StabilizerInBand(stabilizerDeg))
            + "; aileron " + WithGroundBand(PercentWords(aileronPercent), onGround, AileronInBand(aileronPercent))
            + "; rudder " + WithGroundBand(PercentWords(rudderPercent), onGround, RudderInBand(rudderPercent));
    }
}
