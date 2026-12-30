using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Where the aircraft DATUM belongs at a stand whose stop position comes from GSX. GSX's stop position is where the
/// NOSEWHEEL stops, so the datum belongs the nose gear distance short of it ([DCK-16]). Measured in the simulator on
/// 2026-12-24 with the iniBuilds A350-900 (nose gear 24.22 m ahead of the datum):
/// OTHH A7, the Safedock display read "OK 0.1" with the datum 2.80 m past the parking position and "TOO FAR 20.2 mt"
/// with it 22.98 m past; OMDB B1, GSX itself placed the aircraft 8.51 m past the parking position.
/// </summary>
public class DockingNosewheelStopTests
{
    private const double A359Nosewheel = 24.22;

    internal static ParkingSpot OthhA7() => new()
    {
        AirportICAO = "OTHH", Name = "A", Number = 7, HasJetway = true, VdgsType = "SafedockT42",
        Latitude = 25.2606884869133, Longitude = 51.6090421985269, Heading = 148.206,
        StopLatitude = 25.260555392135, StopLongitude = 51.6091334205103, StopHeading = 148.206,
        GateDistanceThreshold = 25.0,
    };

    /// <summary>How far past the parking position the resolved datum stop lies, along the stand's axis.</summary>
    private static double DatumAlong(ParkingSpot gate, GsxOffset offset, double? nosewheel)
    {
        DockingStop stop = DockingStopResolver.Resolve(gate, offset, nosewheel);
        return DockingGeometry.AlongTrackFrom(gate.Latitude, gate.Longitude, stop.Latitude, stop.Longitude, stop.HeadingTrue);
    }

    /// <summary>A stand on the equator facing north, its GSX stop <paramref name="gap"/> metres past the parking position.</summary>
    private static ParkingSpot Stand(double gap, double threshold = 25.0) => new()
    {
        Latitude = 0, Longitude = 0, Heading = 0,
        StopLatitude = gap / DockingGeometry.MetresPerDegLat, StopLongitude = 0, StopHeading = 0,
        GateDistanceThreshold = threshold,
    };

    [Fact]
    public void Othh_a7_puts_the_a350_datum_where_the_safedock_display_said_ok()
        => Assert.Equal(2.80, DatumAlong(OthhA7(), new GsxOffset(9.62, 0), A359Nosewheel), 0.05);

    [Theory]
    [InlineData(21.41, 11.35, A359Nosewheel, 8.5)]  // OMDB B1, where GSX placed the A350-900: 8.51 m
    [InlineData(27.65, 0.0, 26.70, 0.95)]           // PHNL parking 151, where the 777-300ER stood: 0.76 m
    [InlineData(25.1, 5.3, 26.70, 3.7)]             // EDDF A66 with a 777-300ER: well inside its 15 m threshold
    [InlineData(17.4, 0.0, 8.44, 8.96)]             // OTHH A7 with an A320: the function gives it no offset
    public void The_datum_stops_the_nosewheel_distance_short_of_the_gsx_stop(double gap, double offset, double nosewheel, double expected)
        => Assert.Equal(expected, DatumAlong(Stand(gap, 15.0 + gap), new GsxOffset(offset, 0), nosewheel), 0.05);

    [Fact]
    public void A_lateral_offset_still_moves_the_stop_sideways()
    {
        DockingStop stop = DockingStopResolver.Resolve(Stand(20), new GsxOffset(0, 3.0), 10.0);
        Assert.Equal(3.0, stop.Longitude * DockingGeometry.MetresPerDegLat, 0.01);
        Assert.Equal(10.0, stop.Latitude * DockingGeometry.MetresPerDegLat, 0.01);
    }

    [Fact]
    public void A_navdata_stand_stops_the_datum_on_its_parking_position()
    {
        var gate = new ParkingSpot { Latitude = 50.0, Longitude = 8.5, Heading = 70.0 };
        DockingStop stop = DockingStopResolver.Resolve(gate, new GsxOffset(9.0, 1.0), A359Nosewheel);
        Assert.Equal((50.0, 8.5, 70.0, false), (stop.Latitude, stop.Longitude, stop.HeadingTrue, stop.NosewheelUnknown));
    }

    // EFHK pad 604 with the A350-1000 (2026-12-28): GSX's deicing wall says "HOLD" from 31.1 m on, 3 m (its last marker)
    // before the nosewheel reaches the stop, 12.8 m past the parking position. Never a door, and never a gate's offset.
    [Theory]
    [InlineData(28.09, -15.3)]
    [InlineData(8.44, 4.36)]    // an A320: past the parking position
    public void On_a_deice_pad_the_nosewheel_stops_at_the_mark(double nosewheel, double expected)
    {
        ParkingSpot pad = Stand(12.8, threshold: 5.0);   // no circle there: the wall alone decides
        pad.IsDeiceArea = true;
        var doors = new GsxAircraftGeometry(9.37, -3.0, null) { ForemostDoorMetres = 25.80 };
        foreach (GsxOffset? offset in new GsxOffset?[] { GsxOffset.Zero, GsxOffset.ByDoor, null })
        {
            DockingStop stop = DockingStopResolver.Resolve(pad, offset, nosewheel, doors);
            Assert.Equal(expected, stop.Latitude * DockingGeometry.MetresPerDegLat, 0.05);
            Assert.False(stop.Clamped || stop.OffsetUnknown || stop.NosewheelUnknown);
        }
    }

    [Fact]
    public void On_a_deice_pad_without_the_nosewheel_distance_the_parking_position_is_the_limit()
    {
        ParkingSpot pad = Stand(12.8);
        pad.IsDeiceArea = true;
        DockingStop stop = DockingStopResolver.Resolve(pad, GsxOffset.Zero, null);
        Assert.Equal((0.0, true), (Math.Round(stop.Latitude * DockingGeometry.MetresPerDegLat, 2), stop.NosewheelUnknown));
    }

    [Fact]
    public void A_deice_pad_without_a_stop_keeps_the_datum_on_its_position()
    {
        var pad = new ParkingSpot { Latitude = 60.0, Longitude = 25.0, Heading = 70.0, IsDeiceArea = true };
        DockingStop stop = DockingStopResolver.Resolve(pad, GsxOffset.Zero, A359Nosewheel);
        Assert.Equal((60.0, 25.0, 70.0, false), (stop.Latitude, stop.Longitude, stop.HeadingTrue, stop.NosewheelUnknown));
    }

    [Theory]
    [InlineData(17.4, 9.62, 0.0)]    // the stop is ahead of the parking position: held back to it
    [InlineData(-5.0, 2.0, -3.0)]    // already short of it: left alone
    public void An_unknown_nosewheel_never_takes_the_datum_past_the_parking_position(double gap, double offset, double expected)
    {
        DockingStop stop = DockingStopResolver.Resolve(Stand(gap), new GsxOffset(offset, 0), null);
        Assert.True(stop.NosewheelUnknown);
        Assert.Equal(expected, stop.Latitude * DockingGeometry.MetresPerDegLat, 0.01);
    }

    [Fact]
    public void The_occupancy_clamp_measures_the_datum_and_not_the_nosewheel()
    {
        // KBOS E13 with a 777-200: 31.5 m for the nosewheel, 7.6 m for the datum, inside the 25 m circle.
        DockingStop kbos = DockingStopResolver.Resolve(Stand(25.0), new GsxOffset(6.5, 0), 23.9);
        Assert.False(kbos.Clamped);
        Assert.Equal(7.6, kbos.Latitude * DockingGeometry.MetresPerDegLat, 0.01);

        // A datum the offset really pushes out of the circle is still pulled to 2 m inside it.
        DockingStop far = DockingStopResolver.Resolve(Stand(25.0), new GsxOffset(12.0, 0), 8.0);
        Assert.True(far.Clamped);
        Assert.Equal(23.0, far.Latitude * DockingGeometry.MetresPerDegLat, 0.01);
    }

    // The circle has a back as well: outside it GSX offers to reposition, and "docking complete" would be wrong.
    [Theory]
    [InlineData(4.0, 0.0, 15.0, -13.0)]     // 22.7 m behind: brought to 2 m inside
    [InlineData(12.0, 0.0, 15.0, -14.7)]    // inside, however little: left where the profile puts it
    [InlineData(6.2, 14.0, 7.0, -6.5)]      // EDDM 155 with its handler's 14 m: inside its 7 m
    [InlineData(4.0, 0.0, 1.0, 0.0)]        // a threshold smaller than the margin
    public void The_occupancy_clamp_holds_behind_the_parking_position_too(double gap, double offset, double threshold, double expected)
        => Assert.Equal(expected, DatumAlong(Stand(gap, threshold), new GsxOffset(offset, 0), 26.7), 0.05);

    // A stand with a rectangle: GSX counts the aircraft as parked within half its length, whatever the threshold says.
    // Measured at LOWW on 2026-12-27 with the A350-1000 (nosewheel 28.09 m): parked at GSX's own stop at F 45, F 47 and
    // B 58, the edge 20.5 m behind the parking position at F 45 and F 47; not parked at GSX's own stop at F 55.
    [Theory]
    [InlineData(8.29, 12.0, 41.0, -19.8, true)]     // F 45
    [InlineData(8.29, 5.0, 41.0, -19.8, true)]      // F 47
    [InlineData(8.99, 15.0, 60.0, -19.1, true)]     // B 58
    [InlineData(2.69, 8.0, 41.0, -18.5, false)]     // F 55: 25.4 m behind, brought to 2 m inside
    [InlineData(8.29, 25.0, 20.0, -8.0, false)]     // a rectangle shorter than the circle
    public void A_rectangle_replaces_the_threshold(double gap, double threshold, double rectLength, double expected, bool atStop)
    {
        ParkingSpot stand = Stand(gap, threshold);
        stand.GsxRectLength = rectLength;
        Assert.Equal(expected, DatumAlong(stand, GsxOffset.Zero, 28.09), 0.05);
        Assert.Equal(atStop, DockingStopResolver.Resolve(stand, GsxOffset.Zero, 28.09).AtGsxStop);
    }

    // A profile that sets no threshold leaves GSX's own 25 m (RJAA's unset stands, read from its Remote API).
    [Theory]
    [InlineData(8.4, -18.3)]    // RJAA 18, a 777-300ER: inside
    [InlineData(-5.0, -23.0)]   // 31.7 m behind: brought to 2 m inside
    public void A_stand_without_a_threshold_has_the_one_gsx_gives_it(double gap, double expected)
    {
        ParkingSpot stand = Stand(gap);
        stand.GateDistanceThreshold = null;
        Assert.Equal(expected, DatumAlong(stand, GsxOffset.Zero, 26.7), 0.05);
    }

    // 104 stands (VCBI, WSSL, KATL ...) have their "stop position" on the parking position: nobody measured a
    // nosewheel there, and a 777-300ER would stop 26.7 m behind the stand.
    [Theory]
    [InlineData(0.0, 25.0)]
    [InlineData(0.9, 25.0)]
    [InlineData(-0.9, 60.0)]
    public void A_stop_on_the_parking_position_is_a_datum_position(double gap, double threshold)
    {
        Assert.Equal(0.0, DatumAlong(Stand(gap, threshold), GsxOffset.Zero, 26.7), 0.01);
        Assert.Equal(0.0, DatumAlong(Stand(gap, threshold), GsxOffset.Zero, null), 0.01);
    }

    // iniBuilds' A350-1000, its gsx.cfg: door 1 at 25.80 m (preferred), the nosewheel at 28.09 m. And one that prefers its second door.
    private static readonly GsxAircraftGeometry A35KDoors = new(25.80, -2.9, 64.8);
    private static readonly GsxAircraftGeometry SecondDoorPreferred = new(16.0, -2.9, 64.8) { ForemostDoorMetres = 25.80 };

    // [DCK-50]: no stop function and no stop table, so GSX puts a door on its stop. RJAA 18: 2.2 m further than the nosewheel put it.
    [Fact]
    public void Without_a_stop_function_the_door_stops_on_the_gsx_stop()
    {
        DockingStop stop = DockingStopResolver.Resolve(Stand(40.0, 60.0), GsxOffset.ByDoor, 28.09, A35KDoors);
        Assert.Equal((14.20, true), (Math.Round(stop.Latitude * DockingGeometry.MetresPerDegLat, 2), stop.AtGsxStop));
    }

    // The preferred door counts only where a jetway goes to it and the profile does not say to ignore it; else the foremost one.
    [Theory]
    [InlineData(true, false, 24.0)]
    [InlineData(true, true, 14.20)]
    [InlineData(false, false, 14.20)]
    public void The_door_is_the_preferred_one_only_at_a_jetway_that_does_not_ignore_it(bool jetway, bool ignorePreferred, double expected)
    {
        ParkingSpot stand = Stand(40.0, 60.0);
        (stand.HasJetway, stand.GsxIgnorePreferredExit) = (jetway, ignorePreferred);
        DockingStop stop = DockingStopResolver.Resolve(stand, GsxOffset.ByDoor, 28.09, SecondDoorPreferred);
        Assert.Equal(expected, stop.Latitude * DockingGeometry.MetresPerDegLat, 0.05);
    }

    // GSX takes a preferred door up to 15 m behind the nosewheel, else the first one. Measured at YPPH 12 with the door moved
    // in the A350-1000's gsx.cfg (13.15 and 13.05), and unmoved: the A350-900's and the 777-300ER's second door is taken,
    // the A350-1000's (9.37) is not.
    [Theory]
    [InlineData(28.09, 25.80, 13.15, 13.15)]
    [InlineData(28.09, 25.80, 13.05, 25.80)]
    [InlineData(28.09, 25.80, 9.37, 25.80)]
    [InlineData(24.22, 22.01, 9.97, 9.97)]
    [InlineData(26.70, 25.92, 15.62, 15.62)]
    [InlineData(null, 25.80, 16.0, 25.80)]      // cannot be told: the one that stops shorter
    public void A_preferred_door_far_behind_the_nosewheel_is_not_taken(double? nosewheel, double first, double preferred, double onTheStop)
    {
        var doors = new GsxAircraftGeometry(preferred, -2.9, 64.8) { ForemostDoorMetres = first };
        ParkingSpot stand = Stand(40.0, 60.0);
        stand.HasJetway = true;
        Assert.Equal(40.0 - onTheStop,
            DockingStopResolver.Resolve(stand, GsxOffset.ByDoor, nosewheel, doors).Latitude * DockingGeometry.MetresPerDegLat, 0.05);
    }

    // A function that answers zero, or any offset, is an offset of the nosewheel: the doors do not count.
    [Theory]
    [InlineData(0.0, 11.91)]
    [InlineData(3.0, 14.91)]
    public void With_a_stop_function_the_nosewheel_stops_there(double offset, double expected)
        => Assert.Equal(expected, DockingStopResolver.Resolve(Stand(40.0, 60.0), new GsxOffset(offset, 0), 28.09, A35KDoors).Latitude
            * DockingGeometry.MetresPerDegLat, 0.05);

    [Fact]
    public void Without_a_usable_door_the_nosewheel_stops_there()
    {
        foreach (GsxAircraftGeometry? doors in new GsxAircraftGeometry?[] { null, new(-15.0, 2.0, null) })
        {
            DockingStop short_ = DockingStopResolver.Resolve(Stand(40.0, 60.0), GsxOffset.ByDoor, 28.09, doors);
            Assert.Equal(11.91, short_.Latitude * DockingGeometry.MetresPerDegLat, 0.05);
            Assert.Equal((false, true), (short_.AtGsxStop, short_.DoorUnknown));   // up to 14 m short: not "GSX docking complete"
        }
        // The door alone is enough: nothing is unknown then.
        DockingStop stop = DockingStopResolver.Resolve(Stand(40.0, 60.0), GsxOffset.ByDoor, null, A35KDoors);
        Assert.Equal((14.20, false, false, true),
            (Math.Round(stop.Latitude * DockingGeometry.MetresPerDegLat, 2), stop.NosewheelUnknown, stop.DoorUnknown, stop.AtGsxStop));
    }

    // A light aircraft without doors in GSX's data (DA40, nosewheel 1.49 m ahead) loses nothing worth a word, and where the
    // profile gave an offset the door was never asked for.
    [Fact]
    public void A_door_nobody_needs_is_not_unknown()
    {
        foreach (DockingStop stop in new[]
        {
            DockingStopResolver.Resolve(Stand(40.0, 60.0), GsxOffset.ByDoor, 1.49),
            DockingStopResolver.Resolve(Stand(40.0, 60.0), new GsxOffset(0, 0), 28.09),
        })
            Assert.Equal((true, false), (stop.AtGsxStop, stop.DoorUnknown));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.9)]
    public void A_stop_on_the_parking_position_is_a_datum_position_for_the_door_too(double gap)
        => Assert.Equal(0.0, DockingStopResolver.Resolve(Stand(gap), GsxOffset.ByDoor, 28.09, A35KDoors).Latitude, 6);

    // PHNL C5: the author left the stop on the parking position and counts the nosewheel from it.
    [Fact]
    public void An_offset_from_a_stop_on_the_parking_position_still_counts_from_it()
        => Assert.Equal(2.1, DatumAlong(Stand(0), new GsxOffset(28.8, 0), 26.7), 0.05);

    // "GSX docking complete." is said only where GSX takes the aircraft as docked: on its stop, or held back at its circle's edge.
    [Theory]
    [InlineData(17.4, 9.62, 24.22, 25.0, true)]     // OTHH A7
    [InlineData(25.0, 12.0, 8.0, 25.0, true)]       // held back ahead: GSX took an aircraft placed like this (KBOS E13)
    [InlineData(4.0, 0.0, 26.7, 15.0, false)]       // brought forward to the circle: the nosewheel is 9.7 m past the stop
    [InlineData(0.0, 0.0, 26.7, 25.0, false)]       // a stop on the parking position, where the datum is put
    [InlineData(17.4, 9.62, null, 25.0, false)]
    public void The_gsx_docking_is_complete_only_where_gsx_counts_it(double gap, double offset, double? nosewheel, double threshold, bool atStop)
        => Assert.Equal(atStop, DockingStopResolver.Resolve(Stand(gap, threshold), new GsxOffset(offset, 0), nosewheel).AtGsxStop);

    [Fact]
    public void A_stand_without_a_stop_or_with_an_unreadable_offset_is_not_at_the_gsx_stop()
    {
        Assert.False(DockingStopResolver.Resolve(new ParkingSpot { Latitude = 50, Longitude = 8 }, GsxOffset.Zero, 24.22).AtGsxStop);
        Assert.False(DockingStopResolver.Resolve(Stand(20), null, 24.22).AtGsxStop);
    }

    // The profile moves the stop by an amount nobody can read: not zero, so not the stop position.
    [Theory]
    [InlineData(26.7)]
    [InlineData(null)]
    public void An_unreadable_offset_guides_to_the_parking_position_and_says_so(double? nosewheel)
    {
        DockingStop stop = DockingStopResolver.Resolve(Stand(20), null, nosewheel);
        Assert.True(stop.OffsetUnknown);
        Assert.Equal((0.0, 0.0), (stop.Latitude, stop.Longitude));
        Assert.False(DockingStopResolver.Resolve(Stand(20), GsxOffset.Zero, nosewheel).OffsetUnknown);
    }
}
