using System.Globalization;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The stations both ADFs are tuned to, null for one that is tuned to none.</summary>
public sealed record A350AdfStations((double Lat, double Lon)? One, (double Lat, double Lon)? Two)
{
    /// <summary>As the simulator gives them: 0, 0 is no station.</summary>
    public static A350AdfStations Of(double lat1, double lon1, double lat2, double lon2)
    {
        static (double, double)? At(double lat, double lon) => lat == 0 && lon == 0 ? null : (lat, lon);
        return new(At(lat1, lon1), At(lat2, lon2));
    }
}

/// <summary>
/// Where the ND's VOR and localizer bars and its bearing pointers stand. The ND draws the course pointer with its bar as one path, and a
/// bearing pointer as another, so a capture holds only the box round each: the reader takes the simulator's values the aircraft draws them
/// from instead. Null where a radio receives nothing or its value is unread: the ND then draws no bar and no pointer.
/// <para>Measured on the stand at OMDB, 2026-12-25, the VOR MIN tuned (bearing 168): course 165 (error +3.18 degrees) drew the bar 0.6 dots
/// to the right as seen along the course, course 170 (-1.82) to the left, course 120 (+48) at the outer dot on the right, course 350
/// (+178.18, away from the station) to the right again. So a VOR's dot is 5 degrees, and beyond 90 degrees the error counts from the other
/// end of the course. The arrow on the bar points along the course in every one of them, toward the station or away from it: it is no TO or
/// FROM. With ADV tuned, which was not received, the pointer had no bar and there was no needle. The first officer's ND shows VOR 2. A
/// localizer tuned as VOR 1 (110.90) drew needle and bar like a VOR.</para>
/// <para>An ADF's needle: LEN (82 NM) and ABM (42 NM) drew it 51 and 57 degrees left of the nose, the beacons' true places, while the
/// simulator gave ADF SIGNAL 0 and ADF RADIAL 90 for both. The aircraft draws it from the station's position (ADF LATLONALT).
    /// Tuned to 512.0 afterwards, where nothing sends, the block lost its ident and the simulator's position was 0, 0, but the needle stayed
    /// where ABM's had stood: it is said as no station, never as that bearing.</para>
/// <para>The localizer's dot is one degree, as measured on the PFD; on the ND's own scale only the full deflection and its side are
/// proven. The bar is said as the PFD says it (<see cref="A350PfdDeviation"/>), where the aircraft is: "right" for the bar's place would
/// name the opposite side to the PFD's words, and turn over once the aircraft flies against the course.</para>
/// </summary>
public sealed class A350NdBeams
{
    private const double VorDegreesPerDot = 5, LocalizerDegreesPerDot = 1, OuterDot = 2;

    /// <summary>The radio the LS is tuned on, whichever ILS an ND names.</summary>
    private const int LsRadio = 3;

    /// <summary>The bearing each pointer's head stands at on the compass, by its name on the ND.</summary>
    private readonly Dictionary<string, double> _pointers = new(StringComparer.Ordinal);

    /// <summary>How many degrees the course lies to the right of the aircraft, by the receiver's name on the ND.</summary>
    private readonly Dictionary<string, double> _vorErrors = new(StringComparer.Ordinal);

    private readonly double? _localizerError;

    private readonly A350AdfStations? _adf;

    /// <summary>The beams as the streamed values have them (<see cref="A350AVars"/>); <paramref name="cached"/> reads one by its key.</summary>
    public A350NdBeams(Func<string, double?> cached, A350AdfStations? adf = null)
    {
        _adf = adf;
        double? Received(int nav, string has, string name) =>
            cached(A350AVars.KeyOf(has, nav)) is >= 0.5 ? cached(A350AVars.KeyOf(name, nav)) : null;
        double? heading = cached(A350AVars.KeyOf(A350AVars.MagneticHeading, 0));
        foreach (int nav in new[] { 1, 2 })
        {
            if (Received(nav, "NAV HAS NAV", "NAV RADIAL ERROR") is double error) _vorErrors["VOR" + nav] = error;
            if (heading is double h && Received(nav, "NAV HAS NAV", A350AVars.RelativeBearing) is double relative) _pointers["VOR" + nav] = h + relative;
        }
        _localizerError = Received(LsRadio, "NAV HAS LOCALIZER", "NAV RADIAL ERROR");
        if (cached(A350AVars.KeyOf("PLANE LATITUDE", 0)) is double lat && cached(A350AVars.KeyOf("PLANE LONGITUDE", 0)) is double lon
            && cached(A350AVars.KeyOf(A350AVars.MagneticVariation, 0)) is double variation)
        {
            if (adf?.One is { } one) _pointers["ADF1"] = NavigationCalculator.CalculateBearing(lat, lon, one.Lat, one.Lon) - variation;
            if (adf?.Two is { } two) _pointers["ADF2"] = NavigationCalculator.CalculateBearing(lat, lon, two.Lat, two.Lon) - variation;
        }
    }

    /// <summary>Where the aircraft is from the course of the receiver an ND names: "0.6 dots left of course" for "VOR1", "On the localizer"
    /// for "ILS2"; null where it draws no bar.</summary>
    public string? BarLine(string receiver)
    {
        if (A350PfdDeviation.IsLsReceiver(receiver))
            return _localizerError is double e ? Line(e / LocalizerDegreesPerDot, "localizer", "On the localizer") : null;
        return _vorErrors.TryGetValue(receiver, out double error) ? Line(FromNearerEnd(error) / VorDegreesPerDot, "course", "On course") : null;
    }

    /// <summary>"pointer at 168 on the compass" for a bearing pointer ("VOR1", "ADF2"); "no station" for an ADF that receives none; null
    /// where it draws none.</summary>
    public string? PointerWords(string name) => _pointers.TryGetValue(name, out double bearing)
        ? string.Create(CultureInfo.InvariantCulture, $"pointer at {Compass(bearing):000} on the compass")
        : name == "ADF1" && _adf is { One: null } || name == "ADF2" && _adf is { Two: null } ? "no station" : null;

    /// <summary>A course error counted from the end of the course the aircraft is on: 178 is 2 on the same side.</summary>
    private static double FromNearerEnd(double error) => Math.Abs(error) <= 90 ? error : Math.CopySign(180 - Math.Abs(error), error);

    private static string Line(double dots, string of, string on)
    {
        // The bar right of the aircraft: the aircraft is left of it.
        string side = $"{(dots > 0 ? "left" : "right")} of {of}";
        return Math.Abs(dots) >= OuterDot ? "More than 2 dots " + side
            : Math.Abs(dots) < 0.05 ? on : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(dots):0.0} dots {side}");
    }

    /// <summary>Whole degrees, north as 360, as the course beside it is written.</summary>
    private static int Compass(double degrees) =>
        ((int)Math.Round(degrees, MidpointRounding.AwayFromZero) % 360 + 360) % 360 is var d && d == 0 ? 360 : d;
}
