// Characterization tests for MSFSBlindAssist.Services.Gsx.GsxNavdataMerger.
//
// No dedicated probe exists; cases derived by reading Merge/FindNavMatch (the
// position-priority chain: this_parking_pos -> navdata -> stop position as LAST
// resort; and the never-cross-concourse-borrow SAFETY guard) and confirmed by running
// the tests. This is characterization, not spec verification: if a literal ever
// disagrees with actual output, the test must be corrected to match real output, not
// the other way around.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Tests;

public class GsxNavdataMergerTests
{
    private static ParkingSpot Nav(string name, int number, double lat = 1.0, double lon = 2.0, double hdg = 90.0)
        => new ParkingSpot { Name = name, Number = number, Latitude = lat, Longitude = lon, Heading = hdg };

    private static GsxGate Gate(
        string concourse, int number, string suffix = "",
        bool hasParkingPos = false, double lat = 0, double lon = 0, double hdg = 0,
        double? stopLat = null, double? stopLon = null, double? stopHdg = null)
        => new GsxGate
        {
            Concourse = concourse,
            Number = number,
            Suffix = suffix,
            HasParkingPos = hasParkingPos,
            Latitude = lat,
            Longitude = lon,
            Heading = hdg,
            StopLatitude = stopLat,
            StopLongitude = stopLon,
            StopHeading = stopHdg,
        };

    // --- Never-cross-concourse-borrow invariant --------------------------------

    [Fact]
    public void Same_concourse_navdata_candidate_donates_its_coordinates()
    {
        var nav = new List<ParkingSpot> { Nav("A", 12, lat: 10.0, lon: 20.0, hdg: 45.0) };
        var gates = new List<GsxGate> { Gate("A", 12) }; // no parking pos, no stop pos

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        var spot = Assert.Single(result);
        Assert.Equal(10.0, spot.Latitude);
        Assert.Equal(20.0, spot.Longitude);
        Assert.Equal(45.0, spot.Heading);
    }

    [Fact]
    public void Cross_concourse_navdata_candidate_is_dropped_not_borrowed()
    {
        // GSX gate is concourse A12; the ONLY navdata candidate for number 12 is concourse B.
        // A mislabeled coordinate on another pier is worse than omission -> the spot must be
        // dropped entirely (no parking pos / stop pos to fall back on).
        var nav = new List<ParkingSpot> { Nav("B", 12, lat: 10.0, lon: 20.0) };
        var gates = new List<GsxGate> { Gate("A", 12) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        // The GSX A12 gate is dropped (unplaceable); the navdata-only B12 stand survives untouched.
        var spot = Assert.Single(result);
        Assert.Equal("B", spot.Name);
        Assert.Equal(GateSource.Navdata, spot.Source);
    }

    [Fact]
    public void Cross_concourse_candidate_is_dropped_even_with_multiple_same_number_candidates()
    {
        var nav = new List<ParkingSpot>
        {
            Nav("B", 12, lat: 10.0, lon: 20.0),
            Nav("C", 12, lat: 30.0, lon: 40.0),
        };
        var gates = new List<GsxGate> { Gate("A", 12) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        // Neither B12 nor C12 may donate coordinates to the A12 GSX gate.
        Assert.Equal(2, result.Count);
        Assert.All(result, s => Assert.Equal(GateSource.Navdata, s.Source));
    }

    [Fact]
    public void Gate_with_no_concourse_borrows_any_same_number_candidate()
    {
        // GSX gate has NO concourse letter -> best-effort: any same-number candidate is fine
        // (documented as the intentional exception to the concourse-safety guard).
        var nav = new List<ParkingSpot> { Nav("B", 51, lat: 5.0, lon: 6.0) };
        var gates = new List<GsxGate> { Gate("", 51) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        var spot = Assert.Single(result);
        Assert.Equal(5.0, spot.Latitude);
        Assert.Equal(6.0, spot.Longitude);
    }

    // --- Position-priority chain -------------------------------------------------

    [Fact]
    public void GSX_parking_pos_wins_over_navdata_when_both_present()
    {
        var nav = new List<ParkingSpot> { Nav("A", 12, lat: 10.0, lon: 20.0) };
        var gates = new List<GsxGate> { Gate("A", 12, hasParkingPos: true, lat: 99.0, lon: 88.0, hdg: 270.0) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        var spot = Assert.Single(result);
        Assert.Equal(99.0, spot.Latitude);
        Assert.Equal(88.0, spot.Longitude);
        Assert.Equal(270.0, spot.Heading);
    }

    [Fact]
    public void Stop_position_is_used_only_as_the_last_resort()
    {
        // No parking pos, no navdata match at all (no bucket for number 12) -> falls to stop pos.
        var nav = new List<ParkingSpot>();
        var gates = new List<GsxGate> { Gate("A", 12, stopLat: 1.5, stopLon: 2.5, stopHdg: 180.0) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        // The stop is where the NOSEWHEEL goes: a parked datum stands behind it, here north of a stand facing south.
        var spot = Assert.Single(result);
        Assert.Equal(1.5 + 11.4 / DockingGeometry.MetresPerDegLat, spot.Latitude, 1e-7);
        Assert.Equal(2.5, spot.Longitude, 1e-7);
        Assert.Equal((180.0, 1.5, 2.5), (spot.Heading, spot.StopLatitude, spot.StopLongitude));
    }

    // Taken for the parking position itself, the stop put the datum on it, one nosewheel distance too far.
    [Theory]
    [InlineData(24.2, null)]
    [InlineData(24.2, 5.0)]   // LGAV: a circle of 5 m, about a position nobody knows
    [InlineData(5.0, null)]
    public void A_stand_known_only_by_its_stop_still_stops_the_nosewheel_there(double nosewheel, double? threshold)
    {
        GsxGate gate = Gate("A", 12, stopLat: 0, stopLon: 2.5, stopHdg: 0);
        gate.GateDistanceThreshold = threshold;
        ParkingSpot spot = GsxNavdataMerger.Merge([], [gate], "LTFM").Single();
        DockingStop stop = DockingStopResolver.Resolve(spot, GsxOffset.Zero, nosewheel);
        Assert.Equal(-nosewheel, stop.Latitude * DockingGeometry.MetresPerDegLat, 0.01);
    }

    // LittleNavMapProvider calls them "Parking" and "North"; a profile writes [parking 12] and [n parking 12].
    [Theory]
    [InlineData("parking 12", "Parking")]
    [InlineData("n parking 12", "North")]
    [InlineData("sw parking 12", "Southwest")]
    [InlineData("gate n 12", "N")]
    public void A_section_takes_the_position_of_the_navdata_stand_of_its_own_name(string header, string name)
    {
        var gate = GsxProfileParser.ParseLines([$"[{header}]", "parkingsystem_stopposition = 1.0001 2.0 0"]);
        var others = new[] { "Parking", "North", "Southwest", "N", "P" }.Where(n => n != name).Select(n => Nav(n, 12, lat: 1.00005, hdg: 0));
        var result = GsxNavdataMerger.Merge([.. others, Nav(name, 12, hdg: 0)], gate, "WSSS");
        Assert.Equal((1.0, 2.0), (result[0].Latitude, result[0].Longitude));
        Assert.Equal(5, result.Count);
    }

    // ZBAD [gate 101] took the position of K 101, 2.9 km from its own stop.
    [Theory]
    [InlineData("", 2)]
    [InlineData("K", 1)]
    public void A_navdata_stand_the_stop_does_not_belong_to_gives_no_position(string concourse, int stands)
    {
        var result = GsxNavdataMerger.Merge([Nav("K", 101, lat: 1.03, hdg: 0)], [Gate(concourse, 101, stopLat: 1.0, stopLon: 2.0, stopHdg: 0)], "ZBAD");
        Assert.Equal(1.0 - 11.4 / DockingGeometry.MetresPerDegLat, result[0].Latitude, 1e-7);
        Assert.Equal((concourse, stands), (result[0].Name, result.Count));
    }

    [Fact]
    public void Unplaceable_gate_with_no_position_source_at_all_is_dropped()
    {
        var nav = new List<ParkingSpot>();
        var gates = new List<GsxGate> { Gate("A", 12) }; // no parking pos, no nav match, no stop pos

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        Assert.Empty(result);
    }

    [Fact]
    public void Navdata_only_stands_with_no_matching_gate_are_appended_unchanged()
    {
        var nav = new List<ParkingSpot> { Nav("Z", 99, lat: 1.0, lon: 1.0) };
        var gates = new List<GsxGate>();

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        var spot = Assert.Single(result);
        Assert.Equal("Z", spot.Name);
        Assert.Equal(99, spot.Number);
        Assert.Equal(GateSource.Navdata, spot.Source);
    }

    [Fact]
    public void GSX_gate_with_no_concourse_letter_borrows_navdatas_display_name()
    {
        var nav = new List<ParkingSpot> { Nav("P", 209, lat: 1.0, lon: 2.0) };
        var gates = new List<GsxGate> { Gate("", 209) }; // GSX "P 209" style: no concourse letter

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        var spot = Assert.Single(result);
        Assert.Equal("P", spot.Name);
    }

    [Fact]
    public void Matched_navdata_stand_is_not_also_appended_separately()
    {
        var nav = new List<ParkingSpot> { Nav("A", 12, lat: 10.0, lon: 20.0) };
        var gates = new List<GsxGate> { Gate("A", 12) };

        var result = GsxNavdataMerger.Merge(nav, gates, "EDDF");

        Assert.Single(result); // not two entries for the same physical stand
    }
}
