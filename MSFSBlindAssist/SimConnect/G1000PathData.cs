using System.Runtime.InteropServices;

namespace MSFSBlindAssist.SimConnect;

/// <summary>One NAV radio's needles. <see cref="Cdi"/> is -127 to 127, positive LEFT of the front course;
/// <see cref="GlideslopeErrorDeg"/> is positive ABOVE the glideslope.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct G1000PathRadio
{
    public double HasSignal;
    public double HasLocalizer;
    public double LocalizerDeg;
    public double Cdi;
    public double HasGlideslope;
    public double GlideslopeErrorDeg;
}

/// <summary>
/// Where the aeroplane is against the paths of a stock G1000, in one frame (<see cref="SimConnectManager.ReadG1000PathAsync"/>):
/// the CDI's source, the cross track, both NAV radios' needles, and the G1000's own vertical path and glidepath.
/// <see cref="CrossTrackMetres"/> is negative to the RIGHT of course; the two deviations are the path minus the aeroplane, so
/// positive is BELOW the path.
/// </summary>
/// <remarks>Its own file, outside <see cref="SimConnectManager"/>, whose static fields need the simulator's library: the tests
/// check <see cref="Fields"/> against the struct without it.</remarks>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct G1000PathData
{
    public double GpsDrivesNav1;
    public double SelectedNav;
    public double GpsPlanActive;
    public double CrossTrackMetres;
    public double HeadingMagneticDeg;
    public G1000PathRadio Nav1;
    public G1000PathRadio Nav2;
    public double VnavPathMode;
    public double VnavDeviationMetres;
    public double BottomOfDescentMetres;
    public double ApproachMode;
    public double GlidepathServiceLevel;
    public double GlidepathDeviationMetres;
    public double GlidepathDistanceMetres;

    /// <summary>What the struct is filled from, field for field: SimConnect fills it by position. The G1000 writes its L:vars'
    /// feet and metres through a unit, so as plain numbers they are metres (17.7 feet reads 5.4).</summary>
    internal static readonly IReadOnlyList<(string Name, string Units)> Fields =
    [
        ("GPS DRIVES NAV1", "Bool"),
        ("AUTOPILOT NAV SELECTED", "Number"),
        ("GPS IS ACTIVE FLIGHT PLAN", "Bool"),
        ("GPS WP CROSS TRK", "Meters"),
        ("PLANE HEADING DEGREES MAGNETIC", "Degrees"),
        .. RadioFields(1),
        .. RadioFields(2),
        ("L:WTAP_VNav_Path_Mode", "number"),
        ("L:WTAP_VNav_Vertical_Deviation", "number"),
        ("L:WTAP_VNav_Distance_To_BOD", "number"),
        ("L:WTAP_GP_Approach_Mode", "number"),
        ("L:WTAP_GP_Service_Level", "number"),
        ("L:WTAP_GP_Vertical_Deviation", "number"),
        ("L:WTAP_GP_Distance", "number"),
    ];

    private static (string Name, string Units)[] RadioFields(int nav) =>
    [
        ($"NAV HAS NAV:{nav}", "Bool"),
        ($"NAV HAS LOCALIZER:{nav}", "Bool"),
        ($"NAV LOCALIZER:{nav}", "Degrees"),
        ($"NAV CDI:{nav}", "Number"),
        ($"NAV HAS GLIDE SLOPE:{nav}", "Bool"),
        ($"NAV GLIDE SLOPE ERROR:{nav}", "Degrees"),
    ];
}
