using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Where docking stops the aircraft DATUM. The three along-track values are metres past the parking
/// position, for the occupancy clamp's log line.
/// </summary>
public readonly record struct DockingStop(
    double Latitude, double Longitude, double HeadingTrue, bool NosewheelUnknown, bool OffsetUnknown,
    bool Clamped, double BaseStopAlong, double DesiredAlong, double ClampedAlong)
{
    /// <summary>
    /// The nosewheel is on GSX's stop when the datum reaches this point, so docking may say that GSX's docking is complete. Not
    /// where the parking position stands in for the stop, nor where the datum was brought forward into the circle ([DCK-18]).
    /// </summary>
    public bool AtGsxStop { get; init; }
}

/// <summary>
/// Turns a stand's stop position into the point the aircraft datum must reach ([DCK-16]). Pure.
/// <para>
/// GSX's stop position (<c>parkingsystem_stopposition</c>, moved by the airport's <c>.py</c> offset) is
/// where the NOSEWHEEL stops; the simulator reports the datum, and a parking position is a datum
/// position. So the datum stops the nosewheel distance short of GSX's stop. Measured on the Safedock
/// display of OTHH A7 on 2026-12-24 (iniBuilds A350-900): 17.40 + 9.62 - 24.22 = 2.80 m past the
/// parking position reads "OK 0.1"; the datum on the stop itself read "TOO FAR 20.2 mt".
/// </para>
/// </summary>
public static class DockingStopResolver
{
    /// <summary>A stop position no further than this from the parking position is that same point.</summary>
    private const double SamePointMetres = 1.0;

    /// <summary>
    /// How far before or past the parking position GSX still counts the aircraft as parked ([DCK-18]): half the stand's
    /// rectangle where it has one, else the distance threshold. LOWW F 45 (threshold 12 m, rectangle 41 m): 20.5 m.
    /// </summary>
    public static double OccupancyReachMetres(ParkingSpot gate)
        => gate.GsxRectLength / 2 ?? gate.GateDistanceThreshold ?? DockingGeometry.UnsetOccupancyMetres;

    /// <param name="offset">Null: the profile moves the stop, and by how much cannot be read ([DCK-48]).</param>
    public static DockingStop Resolve(ParkingSpot gate, GsxOffset? offset, double? nosewheelMetres)
    {
        double heading = gate.StopHeading ?? gate.Heading;
        if (gate.GsxStopUnknown) return new DockingStop(gate.Latitude, gate.Longitude, heading, false, true, false, 0, 0, 0);

        // No GSX stop position: the parking position is a datum position already, and a .py offset
        // counts from a stop position this stand does not have. Deice pads keep the datum on their
        // stop: GSX's manual says their stop is a nosewheel point too, which nobody has measured.
        if (gate.StopLatitude is not { } stopLat || gate.StopLongitude is not { } stopLon || gate.IsDeiceArea)
            return new DockingStop(gate.StopLatitude ?? gate.Latitude, gate.StopLongitude ?? gate.Longitude,
                heading, false, false, false, 0, 0, 0);

        // The parking position is where the scenery puts a parked datum: the best point there is when the
        // stop is not known, and the right one when the profile's stop is that very point and nothing
        // shifts it, because then nobody measured a nosewheel there (about 100 stands: VCBI, WSSL, KATL ...).
        if (offset is not { } shift)
            return new DockingStop(gate.Latitude, gate.Longitude, heading, false, true, false, 0, 0, 0);
        if (shift == GsxOffset.Zero
            && NavigationCalculator.CalculateDistance(gate.Latitude, gate.Longitude, stopLat, stopLon) * DockingGeometry.MetresPerNm <= SamePointMetres)
            return new DockingStop(gate.Latitude, gate.Longitude, heading, false, false, false, 0, 0, 0);

        double nosewheel = nosewheelMetres ?? 0.0;
        DockingGeometry.ShiftStopMetres(stopLat, stopLon, heading, -nosewheel, 0.0, out double baseLat, out double baseLon);
        DockingGeometry.ShiftStopMetres(stopLat, stopLon, heading,
            shift.LongitudinalMetres - nosewheel, shift.LateralMetres, out double lat, out double lon);

        if (nosewheelMetres == null)
        {
            // Without the distance the datum would run as far as the nosewheel should. The parking
            // position is where the scenery puts a parked datum, so never go past it: short, not far.
            double past = DockingGeometry.AlongTrackFrom(gate.Latitude, gate.Longitude, lat, lon, heading);
            if (past > 0) DockingGeometry.ShiftStopMetres(lat, lon, heading, -past, 0.0, out lat, out lon);
            return new DockingStop(lat, lon, heading, true, false, false, 0, past, Math.Min(past, 0));
        }

        // The circle below is about the parking position: an estimate of it must not move a stop that is known.
        if (gate.PositionEstimated) return new DockingStop(lat, lon, heading, false, false, false, 0, 0, 0) { AtGsxStop = true };

        // Keep the datum where GSX counts the aircraft as parked ([DCK-18]).
        bool clamped = DockingGeometry.ClampStopToOccupancy(
            gate.Latitude, gate.Longitude, baseLat, baseLon, heading, OccupancyReachMetres(gate), ref lat, ref lon,
            out double baseAlong, out double desiredAlong, out double clampedAlong);
        return new DockingStop(lat, lon, heading, false, false, clamped, baseAlong, desiredAlong, clampedAlong)
        {
            AtGsxStop = clampedAlong <= desiredAlong,   // brought forward, the nosewheel is past GSX's stop
        };
    }
}
