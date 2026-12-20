using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What the deviation rows of the output Alt+P PFD readout are built from, read on request: the active nav source
/// of the crew seat's PFD (<c>L:WTGarmin_Nav_ActiveNavSource:n</c> through its mirror; 0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2),
/// then that source's own values. A NAV source: <c>NAV HAS NAV</c>, <c>NAV HAS LOCALIZER</c>, <c>NAV HAS GLIDE SLOPE</c>,
/// <c>NAV CDI</c> (-127 to 127) and <c>NAV GLIDE SLOPE ERROR</c> (degrees) of that receiver. An FMS source: <c>GPS IS
/// ACTIVE FLIGHT PLAN</c>, then what the G3000's GpsSynchronizer (msfssdk.js, run by its MFD) writes: <c>GPS WP CROSS
/// TRK</c> and <c>GPS CDI SCALING</c>, <c>GPS HAS GLIDEPATH</c>, <c>GPS VERTICAL ERROR</c> and <c>GPS GSI SCALING</c>, all
/// in metres. Null is a value not read.
/// </summary>
public sealed record C680NavNeedles(
    double? Source,
    bool? HasNav = null, bool? HasLocalizer = null, bool? HasGlideslope = null,
    double? Cdi = null, double? GlideslopeErrorDeg = null,
    bool? FmsActive = null, double? CrossTrackM = null, double? CdiScaleM = null,
    bool? HasGlidepath = null, double? VerticalErrorM = null, double? GsiScaleM = null);

/// <summary>
/// What the rest of the output Alt+P PFD readout is built from, read on request: the speed tape (IAS, Mach, the speed
/// target in use and its source), the altitude tape (altitude, preselect, vertical speed and the VS target while VS
/// holds one), the heading and its bug, the baro (hPa, or the G3000's STD flag), the minimums (<c>L:WT_MINIMUMS_MODE</c>,
/// <c>DECISION ALTITUDE MSL</c>, <c>DECISION HEIGHT</c>, msfssdk MinimumsSimVarPublisher) and the WT VNAV's own L:vars
/// (path available, target altitude in metres, required vertical speed, distance to top of descent in metres) with the
/// ground speed. Null is a value not read.
/// </summary>
public sealed record C680PfdFlight(
    double? Ias = null, double? Mach = null, double? SpeedTarget = null, double? MachTarget = null, bool? TargetIsMach = null,
    bool? SpeedManual = null, double? Altitude = null, double? Preselect = null, double? VerticalSpeed = null,
    double? VsTarget = null, bool? VsMode = null, double? Heading = null, double? HeadingBug = null, double? BaroHpa = null,
    bool? BaroStd = null, double? MinimumsMode = null, double? DecisionAltitude = null, double? DecisionHeight = null,
    bool? VnavPath = null, double? VnavTargetAltM = null, double? RequiredVs = null, double? TodM = null, double? GroundSpeed = null);

/// <summary>
/// The output Alt+P PFD readout's rows: the FMA rows (<see cref="C680FmaSpeech.Rows"/>), the autopilot line, then the
/// localizer (or course) and glideslope (or glidepath) pointers in dots, as the 737's and 757's PFD windows word them.
/// Pure, so the words and the scaling are pinned by tests; invariant culture.
/// <para>
/// The scaling is the WT G3000's own (PFD.js and garminsdk.js, MSFS 2020 package 2026-12): a NAV source's lateral
/// deviation is <c>NAV CDI / 127</c> and its vertical one <c>-NAV GLIDE SLOPE ERROR / 0.7</c>
/// (NavRadioNavSource.updateLateralDeviation / updateVerticalDeviation); an FMS source's lateral one is
/// <c>-xtk / cdi scale</c> and its glidepath <c>deviation / gsi scale</c> (GpsNavSource), which the GPS SimVars carry
/// sign-flipped (GpsSynchronizer.onXtkChanged / onGpDeviationChanged write <c>-xtk</c> and <c>-deviation</c>). On every
/// scale the PFD draws two dots each side with full scale (1.0) on the second (the HSI rose's dots at 32 and 64 px with
/// <c>--hsi-course-needle-deviation-full</c> 64 px; the HSI map's at 35.6 and 71.2 px with full scale 71 px; the VDI's at
/// 0.5 and 1.0), and holds a pointer at 1.25, its edge (ActiveNavNeedle maxCdiDeflection 1.25, the map's clamp 89 px,
/// VerticalDeviationIndicator.SCALE_MAX 1.25). A positive lateral deviation draws the pointer right; a positive vertical
/// one draws it above the centre.
/// </para>
/// </summary>
public static class C680PfdReadout
{
    /// <summary>Dots per full-scale deviation: the PFD's second dot is full scale.</summary>
    public const double DotsPerFullScale = 2.0;

    /// <summary>Where the PFD holds a pointer, in full-scale units: past it the pointer sits at the scale's edge.</summary>
    public const double EdgeFullScale = 1.25;

    /// <summary>NAV CDI's full-scale value (msfssdk/garminsdk: "the NAV CDI simvar holds the deviation as a range from -127 to 127").</summary>
    public const double CdiFullScale = 127.0;

    /// <summary>The glideslope's full-scale error in degrees (garminsdk NavRadioNavSource.updateVerticalDeviation).</summary>
    public const double GlideslopeFullScaleDeg = 0.7;

    /// <summary>A GPS distance or scale past this many metres is not a value the G3000 wrote (an unset SimVar reads garbage).</summary>
    private const double SaneMetres = 1.0e7;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The window's rows: the FMA rows, the autopilot line, then the needle rows.</summary>
    public static IReadOnlyList<string> Rows(IReadOnlyList<string> fmaRows, string autopilotRow, IReadOnlyList<string> needleRows)
        => fmaRows.Append(autopilotRow).Concat(needleRows).ToList();

    /// <summary>
    /// The whole PFD, top to bottom as the display lays it out: the FMA rows and the autopilot line, the speed tape
    /// (<see cref="SpeedRows"/>), the altitude tape and vertical speed (<see cref="AltitudeRows"/>), the heading, the
    /// needles, then the baro, the minimums and the VNAV figures (<see cref="LowerRows"/>).
    /// </summary>
    public static IReadOnlyList<string> Rows(IReadOnlyList<string> fmaRows, string autopilotRow, C680PfdFlight f,
        double? machThreshold, IReadOnlyList<string> needleRows)
        => fmaRows.Append(autopilotRow).Concat(SpeedRows(f, machThreshold)).Concat(AltitudeRows(f))
            .Append(HeadingRow(f)).Concat(needleRows).Concat(LowerRows(f)).ToList();

    /// <summary>
    /// "Airspeed: 245 knots, Mach 0.62" (Mach from the PFD's own threshold, the panel's <c>mach-threshold</c>; always
    /// when the threshold is unknown), then the speed target in use with its source: "Speed target: 250 knots, Manual".
    /// </summary>
    public static IReadOnlyList<string> SpeedRows(C680PfdFlight f, double? machThreshold)
    {
        string speed = f.Ias is { } ias && double.IsFinite(ias)
            ? $"Airspeed: {Whole(Math.Max(ias, 0))} knots" + (f.Mach is { } m && double.IsFinite(m) && (machThreshold == null || m >= machThreshold)
                ? ", Mach " + m.ToString("0.00", Inv) : "")
            : "Airspeed: not yet read";
        return new[] { speed, SpeedTarget(f.TargetIsMach, f.MachTarget, f.SpeedTarget, f.SpeedManual) };
    }

    /// <summary>"Speed target: 250 knots, Manual" or "Speed target: Mach 0.72, FMS": the target in use with its source (also Shift+S).</summary>
    public static string SpeedTarget(bool? targetIsMach, double? machTarget, double? speedTarget, bool? speedManual)
    {
        string source = speedManual switch { true => ", Manual", false => ", FMS", null => "" };
        return targetIsMach == true && machTarget is { } mt && double.IsFinite(mt) ? $"Speed target: Mach {mt.ToString("0.00", Inv)}{source}"
            : targetIsMach == false && speedTarget is { } st && double.IsFinite(st) ? $"Speed target: {Whole(st)} knots{source}"
            : "Speed target: not yet read";
    }

    /// <summary>
    /// "Altitude: 12340 feet", "Altitude preselect: 15000 feet", then "Vertical speed: 1500 feet per minute up" ("level"
    /// inside <see cref="LevelFpm"/>), with ", target 1500" while VS mode holds a target.
    /// </summary>
    public static IReadOnlyList<string> AltitudeRows(C680PfdFlight f)
    {
        string altitude = f.Altitude is { } a && double.IsFinite(a) ? $"Altitude: {Whole(a)} feet" : "Altitude: not yet read";
        string preselect = f.Preselect is { } p && double.IsFinite(p) ? $"Altitude preselect: {Whole(p)} feet" : "Altitude preselect: not yet read";
        string vs = f.VerticalSpeed is { } v && double.IsFinite(v)
            ? "Vertical speed: " + (Math.Abs(v) < LevelFpm ? "level" : $"{Whole(Math.Abs(v))} feet per minute {(v > 0 ? "up" : "down")}")
            : "Vertical speed: not yet read";
        if (f.VsMode == true && f.VsTarget is { } t && double.IsFinite(t)) vs += $", target {Whole(t)}";
        return new[] { altitude, preselect, vs };
    }

    /// <summary>The preselect row while the PFD draws dashes in its box (no preselect set since power-up).</summary>
    public const string PreselectNotSet = "Altitude preselect: not set";

    /// <summary>Whether <paramref name="row"/> is the readout's preselect row (<see cref="AltitudeRows"/>).</summary>
    public static bool IsPreselectRow(string row) => row.StartsWith("Altitude preselect:", StringComparison.Ordinal);

    /// <summary>Whether <paramref name="row"/> is the readout's altitude row (<see cref="AltitudeRows"/>).</summary>
    public static bool IsAltitudeRow(string row) => row.StartsWith("Altitude:", StringComparison.Ordinal);

    /// <summary>Below this many feet per minute either way the vertical speed reads "level".</summary>
    public const double LevelFpm = 50;

    /// <summary>
    /// "Heading: 095, bug 100", in the PFD's three digits; north is 360, as the PFD's heading and HDG boxes draw it
    /// (garminsdk BearingDisplay: "HDG 360°", seen 2026-12-12).
    /// </summary>
    public static string HeadingRow(C680PfdFlight f)
    {
        static string Deg(double d)
        {
            int whole = (int)Math.Round((((d % 360) + 360) % 360));
            return (whole == 0 ? 360 : whole).ToString("000", Inv);
        }
        if (f.Heading is not { } h || !double.IsFinite(h)) return "Heading: not yet read";
        return $"Heading: {Deg(h)}" + (f.HeadingBug is { } b && double.IsFinite(b) ? $", bug {Deg(b)}" : "");
    }

    /// <summary>
    /// The baro ("Baro: standard", or "Baro: 1013, 29.91" in both units as every aircraft says an altimeter), the
    /// minimums ("Minimums: baro 1200 feet", "radio 200 feet", "off", by <c>L:WT_MINIMUMS_MODE</c>: 0 off, 1 baro, 2 radio,
    /// msfssdk MinimumsMode), then the VNAV row and the top of descent while VNAV has a path.
    /// </summary>
    public static IReadOnlyList<string> LowerRows(C680PfdFlight f)
    {
        var rows = new List<string>
        {
            f.BaroStd == true ? "Baro: standard"
                : f.BaroHpa is { } hpa && double.IsFinite(hpa) && hpa > 0
                    ? "Baro: " + AltimeterPhrase.BothUnits((int)Math.Round(hpa, MidpointRounding.AwayFromZero), hpa / AltimeterPhrase.HpaPerInHg)
                    : "Baro: not yet read",
            MinimumsRow(f.MinimumsMode, f.DecisionAltitude, f.DecisionHeight),
        };
        if (f.VnavPath == true)
        {
            var parts = new List<string>();
            if (f.VnavTargetAltM is { } ta && double.IsFinite(ta) && ta > 0) parts.Add($"target altitude {Whole(ta * FeetPerMetre)} feet");
            if (f.RequiredVs is { } rv && double.IsFinite(rv) && Math.Abs(rv) >= 1) parts.Add($"required vertical speed {Whole(rv)} feet per minute");
            if (parts.Count > 0) rows.Add("VNAV: " + string.Join(", ", parts));
        }
        rows.Add(TopOfDescent(f.VnavPath, f.TodM, f.GroundSpeed));
        return rows;
    }

    /// <summary>"Minimums: baro 1200 feet", "Minimums: radio 200 feet", "Minimums: off".</summary>
    public static string MinimumsRow(double? mode, double? decisionAltitude, double? decisionHeight)
        => mode is not { } m || !double.IsFinite(m) ? "Minimums: not yet read"
            : (int)Math.Round(m) switch
            {
                0 => "Minimums: off",
                1 when decisionAltitude is { } da && double.IsFinite(da) => $"Minimums: baro {Whole(da)} feet",
                2 when decisionHeight is { } dh && double.IsFinite(dh) => $"Minimums: radio {Whole(dh)} feet",
                _ => "Minimums: not yet read",
            };

    /// <summary>Feet in a metre: the WT VNAV L:vars are metres.</summary>
    public const double FeetPerMetre = 1 / 0.3048;

    /// <summary>Metres in a nautical mile.</summary>
    public const double MetresPerNm = 1852;

    /// <summary>
    /// "Top of descent: 31 minutes, 222 miles": the WT VNAV's <c>L:WTAP_VNav_Distance_To_TOD</c> (metres) and the time
    /// at the ground speed, as the VNAV page's "TOD" time. The page leaves it blank until VNAV has a path
    /// (<c>L:WTAP_VNav_Path_Available</c> 0 in the climb, measured 2026-12-07), so this says "not shown yet" then; a
    /// distance of zero or less is "none ahead".
    /// </summary>
    public static string TopOfDescent(bool? pathAvailable, double? todMetres, double? groundSpeedKt)
    {
        if (pathAvailable == null || todMetres is not { } d || !double.IsFinite(d)) return "Top of descent: not yet read";
        if (pathAvailable == false) return "Top of descent: not shown yet";
        if (d <= 0) return "Top of descent: none ahead";
        double nm = d / MetresPerNm;
        string miles = $"{Whole(nm)} miles";
        return groundSpeedKt is { } gs && double.IsFinite(gs) && gs >= 1
            ? $"Top of descent: {C680Destination.Hm(nm / gs * 3600)}, {miles}"
            : $"Top of descent: {miles}";
    }

    private static string Whole(double v) => (Math.Round(v, MidpointRounding.AwayFromZero) + 0.0).ToString("0", Inv);

    /// <summary>
    /// "Autopilot: AP, YD, FD": what the GMC's AP, YD and flight director buttons show engaged, as the DA40's PFD row
    /// and the 737's AFDS column. "FD" for both directors, "FD left" or "FD right" for one; "none" with nothing on;
    /// "not yet read" before any of the four is delivered.
    /// </summary>
    public static string AutopilotRow(double? ap, double? yd, double? fdLeft, double? fdRight)
    {
        if (ap == null && yd == null && fdLeft == null && fdRight == null) return "Autopilot: not yet read";
        static bool On(double? v) => v is > 0.5;
        var parts = new List<string>();
        if (On(ap)) parts.Add("AP");
        if (On(yd)) parts.Add("YD");
        if (On(fdLeft) && On(fdRight)) parts.Add("FD");
        else if (On(fdLeft)) parts.Add("FD left");
        else if (On(fdRight)) parts.Add("FD right");
        return "Autopilot: " + (parts.Count > 0 ? string.Join(", ", parts) : "none");
    }

    /// <summary>The lateral row then the vertical row, for the source the reading names.</summary>
    public static IReadOnlyList<string> NeedleRows(C680NavNeedles n)
    {
        int? source = n.Source is { } s && double.IsFinite(s) ? (int)Math.Round(s) : null;
        return source switch
        {
            0 or 1 => NavRows(n, source.Value + 1),
            2 or 3 => FmsRows(n),
            _ => new[] { "Navigation source: not available" },
        };
    }

    /// <summary>The PFD's name for a NAV source: "LOC1" on a localizer, "VOR1" on a station, "NAV1" with no signal.</summary>
    public static string NavSourceName(int receiver, bool? hasNav, bool? hasLocalizer)
        => (hasLocalizer == true ? "LOC" : hasNav == true ? "VOR" : "NAV") + receiver.ToString(Inv);

    private static IReadOnlyList<string> NavRows(C680NavNeedles n, int receiver)
    {
        string name = NavSourceName(receiver, n.HasNav, n.HasLocalizer);
        string kind = n.HasLocalizer == true ? "Localizer" : "Course";
        string lateral = n.HasNav == false ? $"{kind}, {name}: no signal"
            : n.HasNav == true && n.Cdi is { } cdi && double.IsFinite(cdi) && Math.Abs(cdi) <= CdiFullScale * 2
                ? $"{kind}, {name}: pointer {Pointer(cdi / CdiFullScale, vertical: false)}"
                : $"{kind}, {name}: not available";
        string vertical = n.HasGlideslope == false ? "No glideslope"
            : n.HasGlideslope == true && n.GlideslopeErrorDeg is { } err && double.IsFinite(err) && Math.Abs(err) < 90
                ? $"Glideslope: pointer {Pointer(-err / GlideslopeFullScaleDeg, vertical: true)}"
                : "Glideslope: not available";
        return new[] { lateral, vertical };
    }

    private static IReadOnlyList<string> FmsRows(C680NavNeedles n)
    {
        string lateral = n.FmsActive == false ? "Course, FMS: no active flight plan"
            : n.FmsActive == true && Metres(n.CdiScaleM) is { } scale && scale > 0 && Metres(n.CrossTrackM) is { } xtk
                ? $"Course, FMS: pointer {Pointer(xtk / scale, vertical: false)}"
                : "Course, FMS: not available";
        string vertical = n.HasGlidepath == false ? "No glidepath"
            : n.HasGlidepath == true && Metres(n.GsiScaleM) is { } gsi && gsi > 0 && Metres(n.VerticalErrorM) is { } err
                ? $"Glidepath: pointer {Pointer(-err / gsi, vertical: true)}"
                : "Glidepath: not available";
        return new[] { lateral, vertical };
    }

    private static double? Metres(double? v) => v is { } x && double.IsFinite(x) && Math.Abs(x) < SaneMetres ? x : null;

    /// <summary>
    /// Where a pointer sits for a deviation in full-scale units: "0.4 dots right", "1.2 dots below", "centred", or "at
    /// the right edge" once the PFD holds it there. Tenths of a dot, as the 737 and 757 say them.
    /// </summary>
    public static string Pointer(double fullScale, bool vertical)
    {
        if (Math.Abs(fullScale) >= EdgeFullScale)
            return "at the " + (vertical ? (fullScale > 0 ? "top" : "bottom") : (fullScale > 0 ? "right" : "left")) + " edge";
        double dots = Math.Round(fullScale * DotsPerFullScale, 1, MidpointRounding.AwayFromZero);
        if (dots == 0) return "centred";
        string side = vertical ? (dots > 0 ? "above" : "below") : (dots > 0 ? "right" : "left");
        return $"{Math.Abs(dots).ToString("0.0", Inv)} dots {side}";
    }
}
