using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// Ctrl+N in output mode: where the aeroplane is against the paths the stock G1000 is giving it, sideways and then
/// vertically, for every aircraft on it. "On course. 2 feet below glidepath."
///
/// Every sentence is the aeroplane's place against the path, as a controller's talk-down says it: on, above or below, right or
/// left of it. Never where the path is, and never "high" or "low", which sound like a fault while the descent is still ahead
/// (the owner, 2026-12-31).
///
/// An aircraft needs one line: <see cref="SayAsync"/> from its <c>HotkeyAction.ReadNavPath</c> case, with how it speaks a
/// distance. Nothing is registered per aircraft and nothing runs between presses: one press is one read
/// (<see cref="SimConnectManager.ReadG1000PathAsync"/>), so every figure is of the same instant.
///
/// ⚠️ THE SIGNS DISAGREE WITH EACH OTHER, and this is the one place that turns them into words.
///   - GPS WP CROSS TRK is negative to the RIGHT (the G1000's GpsSynchronizer writes its cross track times -1).
///   - NAV CDI is positive to the LEFT of the front course (APNavDirector, APBackCourseDirector).
///   - NAV GLIDE SLOPE ERROR is positive ABOVE the glideslope.
///   - WTAP_VNav_Vertical_Deviation and WTAP_GP_Vertical_Deviation are the path minus the aeroplane: positive is BELOW it.
///     The MFD's V DEV shows the first one times -1.
/// </summary>
internal static class G1000PathReadout
{
    internal const string NoAnswer = "Path information not available.";

    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1);

    private const double FeetPerMetre = 1 / 0.3048, FeetPerNm = 1852 * FeetPerMetre;

    /// <summary>Within this of the course is on it. Tight, since on short final it decides between runway and grass.</summary>
    private const double OnCourseFt = 50;

    /// <summary>The G1000 holds the glidepath's figure at this, so from here on it is "more than". The VNV path's has no such
    /// limit and is said as it is.</summary>
    private const double GlidepathLimitFt = 1000;

    /// <summary>The path deviation with no path: the G1000 writes 2^53 feet, and its own MFD shows none past 10,000.</summary>
    private const double NoPathFt = 10_000;

    /// <summary>A needle's full deflection, in the dots BA reads off the PFD (<c>A.courseRow</c>, <c>A.verticalRows</c>),
    /// and what the sim gives for it.</summary>
    private const double FullDots = 2.5, FullCdi = 127, FullGlideslopeDeg = 0.7;

    // L:WTAP_VNav_Path_Mode and L:WTAP_GP_Approach_Mode (VNavPathMode and ApproachGuidanceMode in msfs-avionics-mirror).
    private const int PathArmed = 1, PathActive = 2;
    private const int GlideslopeArmed = 1, GlideslopeActive = 2, GlidepathArmed = 3, GlidepathActive = 4;

    /// <summary>Reads and speaks it. Call on the UI thread; never throws.</summary>
    /// <param name="read">The one-shot read, null when the sim does not answer.</param>
    /// <param name="distanceText">A distance in nautical miles, as the aircraft speaks it.</param>
    internal static async Task SayAsync(Func<TimeSpan, Task<G1000PathData?>> read, ScreenReaderAnnouncer announcer,
        Func<double, string> distanceText)
    {
        try
        {
            announcer.AnnounceImmediate(await read(ReadTimeout) is { } data ? Compose(data, distanceText) : NoAnswer);
        }
        catch (Exception ex) { Utils.Logging.Log.Debug("G1000", $"Path readout: {ex.Message}"); }
    }

    internal static string Compose(in G1000PathData d, Func<double, string> distanceText)
    {
        bool gps = d.GpsDrivesNav1 >= 0.5;
        int nav = d.SelectedNav >= 1.5 ? 2 : 1;
        var radio = nav == 2 ? d.Nav2 : d.Nav1;
        // Pointing the other way down the localizer: on its back course, or on a downwind for the front one.
        bool reversed = !gps && radio.HasLocalizer >= 0.5
            && Math.Abs(Math.IEEERemainder(d.HeadingMagneticDeg - radio.LocalizerDeg, 360)) > 90;
        string sideways = gps ? GpsCourse(d, distanceText) : RadioCourse(radio, nav, reversed);

        // The path being flown first. With the approach's own path captured the VNV path is over, and the G1000 drops it too.
        int approach = Mode(d.ApproachMode);
        string? vnv = approach is GlideslopeActive or GlidepathActive ? null : VnvPath(d, gps);
        string? down = gps ? Glidepath(d, approach) : reversed ? null : Glideslope(radio, approach);   // a back course has none

        string vertical = string.Join(" ", new[] { vnv, down }.Where(s => s != null));
        return $"{sideways} {(vertical.Length > 0 ? vertical : "No vertical path.")}";
    }

    // ---- sideways

    private static string GpsCourse(in G1000PathData d, Func<double, string> distanceText)
    {
        // ⚠️ Exactly 0 is the G1000's "none": a leg flown on a heading, or not tracking (NavdataComputer.computeTrackingData).
        // "On course" there would be said wherever the aeroplane is.
        if (d.GpsPlanActive < 0.5 || d.CrossTrackMetres == 0) return "No course.";
        double feet = Math.Abs(d.CrossTrackMetres) * FeetPerMetre;
        if (feet <= OnCourseFt) return "On course.";
        double nm = feet / FeetPerNm;
        // A tenth of a mile is 600 feet, far too coarse near a runway.
        string away = nm < 0.1 ? $"{Rounded(feet, 10)} feet" : distanceText(nm);
        return $"{away} {(d.CrossTrackMetres < 0 ? "right" : "left")} of course.";
    }

    private static string RadioCourse(in G1000PathRadio r, int nav, bool reversed)
    {
        if (r.HasSignal < 0.5) return $"No NAV {nav} signal.";
        double left = r.Cdi / FullCdi;
        if (!reversed) return Needle(r.HasLocalizer >= 0.5 ? "localizer" : "course", left, "left of", "right of");

        // Off the scale this may be a downwind, where the front course's side is not the pilot's: no side, and no back course.
        // Within it, the back course is being flown, and the front course's left is the pilot's right.
        return Dots(left) >= FullDots ? "Full scale off localizer." : Needle("back course", -left, "left of", "right of");
    }

    // ---- vertically

    private static string? VnvPath(in G1000PathData d, bool gps)
    {
        bool armed = Mode(d.VnavPathMode) == PathArmed, active = Mode(d.VnavPathMode) == PathActive;
        // Flying a NAV radio, the G1000 shows the path only while the autopilot is on it. The figure goes on, and beside a
        // glideslope flown by hand it would contradict it.
        if (!gps && !active) return null;
        double below = d.VnavDeviationMetres * FeetPerMetre;
        // The last figure stays when there is no descent left to fly (18 feet, parked after the landing). The G1000's own
        // pages count it only with the path active or a bottom of descent still ahead.
        if (Math.Abs(below) <= NoPathFt && (active || d.BottomOfDescentMetres > 0)) return InFeet("VNV path", below, armed);
        return armed ? "VNV path armed." : active ? "VNV path active." : null;
    }

    private static string? Glidepath(in G1000PathData d, int approach)
    {
        // As the PFD has it: a distance of 0 or less is past the runway, where the figure stays but means nothing.
        if (d.GlidepathServiceLevel < 0.5 || d.GlidepathDistanceMetres <= 0) return null;
        return InFeet("glidepath", d.GlidepathDeviationMetres * FeetPerMetre, approach == GlidepathArmed, GlidepathLimitFt);
    }

    private static string? Glideslope(in G1000PathRadio r, int approach)
    {
        if (r.HasGlideslope < 0.5) return null;
        return Needle("glideslope", r.GlideslopeErrorDeg / FullGlideslopeDeg, "above", "below", approach == GlideslopeArmed);
    }

    // ---- the sentence: how far, which side, of what

    /// <summary>A path in feet, <paramref name="below"/> being how far the aeroplane is below it.</summary>
    private static string InFeet(string path, double below, bool armed, double limitFt = double.PositiveInfinity)
    {
        double feet = Math.Abs(below);
        string much = feet < 0.5 ? ""
            : feet >= limitFt - 0.5 ? $"More than {Rounded(limitFt, 1)} feet"
            : feet < 1.5 ? "1 foot"
            : $"{Rounded(feet, feet < 100 ? 1 : feet < 1000 ? 10 : 100)} feet";
        return Sentence(much, below > 0 ? "below" : "above", path, armed);
    }

    /// <summary>A needle, <paramref name="deflection"/> from -1 to 1 of its full scale.</summary>
    private static string Needle(string path, double deflection, string positive, string negative, bool armed = false)
    {
        double dots = Dots(deflection);
        string much = dots < 0.1 ? "" : dots >= FullDots ? "Full scale" : FormattableString.Invariant($"{dots:0.0} dots");
        return Sentence(much, deflection > 0 ? positive : negative, path, armed);
    }

    private static string Sentence(string much, string side, string path, bool armed) =>
        (much.Length == 0 ? $"On {path}" : $"{much} {side} {path}") + (armed ? ", armed." : ".");

    private static double Dots(double deflection) => Math.Round(Math.Abs(deflection) * FullDots, 1, MidpointRounding.AwayFromZero);

    private static int Mode(double value) => (int)Math.Round(value);

    private static string Rounded(double feet, double step) =>
        FormattableString.Invariant($"{Math.Round(feet / step, MidpointRounding.AwayFromZero) * step:0}");
}
