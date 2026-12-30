using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Whether a profile section's stop position can belong to a stand found by its name alone. Over the 11,066 installed
/// sections that have both points, the stop lies 14.7 m behind to 42.3 m ahead of the parking position and up to 5.8 m
/// beside it; a navdata stand of the same name can be 12 m beside it (WSSS).
/// </summary>
internal static class GsxStopPlausibility
{
    private const double MaxBehindMetres = 15, MaxAheadMetres = 50, MaxBesideMetres = 15, MaxTurnDegrees = 30;

    /// <summary>The section's stop lies in front of the stand, along the stand's axis.</summary>
    public static bool InFrontOf(ParkingSpot stand, GsxGate section)
    {
        if (section.StopLatitude is not { } lat || section.StopLongitude is not { } lon) return false;
        double heading = section.StopHeading ?? stand.Heading;
        if (Math.Abs(DockingGeometry.NormalizeDeg180(stand.Heading - heading)) > MaxTurnDegrees) return false;
        double along = DockingGeometry.AlongTrackFrom(stand.Latitude, stand.Longitude, lat, lon, heading);
        double beside = DockingGeometry.AlongTrackFrom(stand.Latitude, stand.Longitude, lat, lon, heading + 90);
        return along is >= -MaxBehindMetres and <= MaxAheadMetres && Math.Abs(beside) <= MaxBesideMetres;
    }
}
