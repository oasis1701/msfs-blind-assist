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
    /// GSX takes the aircraft here as docked, so docking may say that GSX's docking is complete: the nosewheel, or the door GSX
    /// goes by, is on GSX's stop, or held back before it at the edge of GSX's circle, where GSX still counts it as parked
    /// (KBOS E13). Not where the parking position stands in for the stop, where the datum was brought forward into the circle
    /// ([DCK-18]), nor where the door is not known.
    /// </summary>
    public bool AtGsxStop { get; init; }

    /// <summary>GSX puts a door on this stop and that door is not known: the nosewheel stops there, short of it by at most its
    /// own distance from the datum (a 777-300ER 11 m, an A350-900 14 m).</summary>
    public bool DoorUnknown { get; init; }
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
/// <para>
/// A stand whose profile gives it no stop function and no stop table has a DOOR stop there instead
/// ([DCK-50]). Measured at RJAA 18 on 2026-12-27 (iniBuilds A350-1000, nosewheel 28.09 m, door 25.80 m):
/// with the nosewheel on the stop position GSX wanted 2.2 m more.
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

    /// <summary>
    /// How far behind the nosewheel GSX still takes the preferred door ([DCK-50]). Measured at YPPH 12 on 2026-12-28 with
    /// the A350-1000's second door moved in its <c>gsx.cfg</c>: 14.94 m is taken, 15.04 m is not.
    /// </summary>
    private const double PreferredDoorReachMetres = 15.0;

    /// <summary>A nosewheel no further ahead of the datum than this (a light aircraft's) is as good as its door: GSX publishes
    /// no doors for many of them, and nothing worth a word is lost.</summary>
    private const double DoorCountsMetres = 3.0;

    // The door GSX puts on the stop: the preferred one where there is a jetway for it, unless the profile says to ignore
    // that or it is too far back (or that cannot be told: too short is safer than too far), else the one furthest ahead.
    // One behind the datum is not taken: far past the stand, and nobody has measured it.
    private static double? DoorMetres(ParkingSpot gate, GsxAircraftGeometry? doors, double? nosewheelMetres)
    {
        bool preferred = gate.HasJetway && !gate.GsxIgnorePreferredExit
            && nosewheelMetres - doors?.DoorLongitudinalMetres <= PreferredDoorReachMetres;
        return (preferred ? doors?.DoorLongitudinalMetres : doors?.ForemostDoorMetres) is > 0 and var door ? door : null;
    }

    /// <param name="offset">Null: the profile moves the stop, and by how much cannot be read ([DCK-48]).</param>
    /// <param name="doors">Used where <paramref name="offset"/> is <see cref="GsxOffset.ByDoor"/>; not known, the nosewheel
    /// stops there, short of GSX's stop (<see cref="DockingStop.DoorUnknown"/>).</param>
    public static DockingStop Resolve(ParkingSpot gate, GsxOffset? offset, double? nosewheelMetres, GsxAircraftGeometry? doors = null)
    {
        double heading = gate.StopHeading ?? gate.Heading;
        if (gate.GsxStopUnknown) return new DockingStop(gate.Latitude, gate.Longitude, heading, false, true, false, 0, 0, 0);

        // No GSX stop position: the parking position is a datum position already, and a .py offset
        // counts from a stop position this stand does not have.
        if (gate.StopLatitude is not { } stopLat || gate.StopLongitude is not { } stopLon)
            return new DockingStop(gate.Latitude, gate.Longitude, heading, false, false, false, 0, 0, 0);

        // At a deice pad the nosewheel stops on the mark, never a door, and a gate's offset is not the pad's. Measured on
        // the deicing wall of EFHK pads 603 and 604 on 2026-12-28 (A350-1000).
        if (gate.IsDeiceArea) offset = GsxOffset.Zero;

        // The parking position is where the scenery puts a parked datum: the best point there is when the
        // stop is not known, and the right one when the profile's stop is that very point and nothing
        // shifts it, because then nobody measured a nosewheel there (about 100 stands: VCBI, WSSL, KATL ...).
        if (offset is not { } shift)
            return new DockingStop(gate.Latitude, gate.Longitude, heading, false, true, false, 0, 0, 0);
        if (shift is { LongitudinalMetres: 0, LateralMetres: 0 }
            && NavigationCalculator.CalculateDistance(gate.Latitude, gate.Longitude, stopLat, stopLon) * DockingGeometry.MetresPerNm <= SamePointMetres)
            return new DockingStop(gate.Latitude, gate.Longitude, heading, false, false, false, 0, 0, 0);

        // What stops on GSX's mark, metres ahead of the datum. The door moves the stop like an offset does, so the
        // circle below measures its base with the nosewheel.
        double? door = shift.AlignsDoor ? DoorMetres(gate, doors, nosewheelMetres) : null;
        double? onMark = door ?? nosewheelMetres;
        bool doorUnknown = shift.AlignsDoor && door == null && nosewheelMetres > DoorCountsMetres;
        DockingGeometry.ShiftStopMetres(stopLat, stopLon, heading, -(nosewheelMetres ?? onMark ?? 0.0), 0.0, out double baseLat, out double baseLon);
        DockingGeometry.ShiftStopMetres(stopLat, stopLon, heading,
            shift.LongitudinalMetres - (onMark ?? 0.0), shift.LateralMetres, out double lat, out double lon);

        if (onMark == null)
        {
            // Without the distance the datum would run as far as the nosewheel should. The parking
            // position is where the scenery puts a parked datum, so never go past it: short, not far.
            double past = DockingGeometry.AlongTrackFrom(gate.Latitude, gate.Longitude, lat, lon, heading);
            if (past > 0) DockingGeometry.ShiftStopMetres(lat, lon, heading, -past, 0.0, out lat, out lon);
            return new DockingStop(lat, lon, heading, true, false, false, 0, past, Math.Min(past, 0));
        }

        // The circle below is about the parking position: an estimate of it must not move a stop that is known. A deice pad
        // has none: its wall alone decides.
        if (gate.PositionEstimated || gate.IsDeiceArea)
            return new DockingStop(lat, lon, heading, false, false, false, 0, 0, 0) { AtGsxStop = !doorUnknown, DoorUnknown = doorUnknown };

        // Keep the datum where GSX counts the aircraft as parked ([DCK-18]).
        bool clamped = DockingGeometry.ClampStopToOccupancy(
            gate.Latitude, gate.Longitude, baseLat, baseLon, heading, OccupancyReachMetres(gate), ref lat, ref lon,
            out double baseAlong, out double desiredAlong, out double clampedAlong);
        return new DockingStop(lat, lon, heading, false, false, clamped, baseAlong, desiredAlong, clampedAlong)
        {
            AtGsxStop = !doorUnknown && clampedAlong <= desiredAlong,   // brought forward, the nosewheel is past GSX's stop
            DoorUnknown = doorUnknown,
        };
    }
}
