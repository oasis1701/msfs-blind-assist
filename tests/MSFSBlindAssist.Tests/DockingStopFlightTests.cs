using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Tests;

/// <summary>The docking manager flown along the axis of OTHH A7: where it stops the aircraft, and what it says.</summary>
[Collection("SettingsManagerGlobalState")]
public sealed class DockingStopFlightTests : IDisposable
{
    private readonly bool _enabled = SettingsManager.Current.DockingGuidanceEnabled;
    private readonly double _tone = SettingsManager.Current.TaxiGuidanceToneVolume, _beep = SettingsManager.Current.DockingBeepVolume;
    private readonly SpeechCapture _speech = new();
    private readonly DockingGuidanceManager _docking;
    private readonly ParkingSpot _gate = DockingNosewheelStopTests.OthhA7();
    private int _completed;

    public DockingStopFlightTests()
    {
        SettingsManager.Current.DockingGuidanceEnabled = true;
        SettingsManager.Current.TaxiGuidanceToneVolume = 0;
        SettingsManager.Current.DockingBeepVolume = 0;
        _docking = new DockingGuidanceManager(_speech);
        _docking.DockingCompleted += () => _completed++;
        _docking.SetDestinationGate(_gate);
        _docking.SetStopOffset(new GsxOffset(9.62, 0));
        _docking.SetNosewheelDistance(24.22);
        _docking.SetEngageRangeMetres(25);
    }

    public void Dispose()
    {
        _docking.Dispose();
        SettingsManager.Current.DockingGuidanceEnabled = _enabled;
        SettingsManager.Current.TaxiGuidanceToneVolume = _tone;
        SettingsManager.Current.DockingBeepVolume = _beep;
    }

    /// <summary>One frame with the datum <paramref name="past"/> metres past the parking position and <paramref name="right"/> of the axis.</summary>
    private void Frame(double past, double right = 0, double headingOff = 0, double speed = 1.0)
    {
        DockingGeometry.ShiftStopMetres(_gate.Latitude, _gate.Longitude, _gate.Heading, past, right, out double lat, out double lon);
        _docking.UpdatePosition(lat, lon, _gate.Heading + headingOff, 0, speed);
    }

    private void Roll(double from, double to, double right = 0, double headingOff = 0)
    {
        double step = to > from ? 0.25 : -0.25;
        for (double at = from; step > 0 ? at <= to : at >= to; at += step) Frame(at, right, headingOff);
    }

    [Fact]
    public void The_a350_docks_where_the_safedock_display_says_ok()
    {
        Roll(-15, 2.0);
        Assert.DoesNotContain(_speech.All, s => s.Contains("complete"));
        Roll(2.0, 2.8);
        Assert.Equal("GSX docking complete. Aligned with gate. Parking brake.", _speech.All[^1]);
        Assert.Equal(1, _completed);
    }

    [Fact]
    public void An_unknown_nosewheel_is_said_when_docking_engages()
    {
        _docking.SetNosewheelDistance(null);
        Roll(-15, -14);
        Assert.Contains("Nosewheel distance unknown, guiding to the parking position.", _speech.All[0]);
    }

    [Fact]
    public void An_unknown_nosewheel_is_said_at_a_deice_pad_too()
    {
        ParkingSpot pad = DockingNosewheelStopTests.OthhA7();
        pad.IsDeiceArea = true;
        _docking.SetDestinationGate(pad);
        _docking.SetNosewheelDistance(null);
        Roll(-15, -14);
        Assert.StartsWith("Deicing guidance. ", _speech.All[0]);
        Assert.Contains("Nosewheel distance unknown, guiding to the parking position.", _speech.All[0]);
    }

    // Output Y says the same as the callout, for as long as docking guides: a VDGS display will disagree.
    [Fact]
    public void Output_y_says_that_the_stop_is_only_the_parking_position()
    {
        Roll(-15, -10);
        Assert.DoesNotContain("parking position", _docking.GetStatusAnnouncement());
        _docking.SetStopOffset((GsxOffset?)null);
        Frame(-9.75);
        Assert.EndsWith(" GSX stop for this aircraft unknown, guiding to the parking position.", _docking.GetStatusAnnouncement());
        _docking.SetNosewheelDistance(null);
        Roll(-9.5, 0);
        Assert.Equal("Parked at the parking position. Guidance complete.", _docking.GetStatusAnnouncement());
    }

    // The offset belongs to the aircraft it was read for: OTHH A7 gives the A350 9.62 m and an A320 none.
    [Fact]
    public void A_change_of_aircraft_reads_the_stop_offset_again()
    {
        GsxOffset? offset = new GsxOffset(9.62, 0);
        _docking.SetStopOffset(() => offset);
        Roll(-15, -10);
        string before = _docking.GetStatusAnnouncement();
        offset = GsxOffset.Zero;
        _docking.SetNosewheelDistance(8.44);
        _docking.RefreshStopOffset();
        Roll(-10, 8.96);    // 17.40 - 8.44
        Assert.NotEqual("", before);
        Assert.Equal("GSX docking complete. Aligned with gate. Parking brake.", _speech.All[^1]);
    }

    [Fact]
    public void The_next_stand_does_not_get_the_last_one_s_offset()
    {
        int asked = 0;
        _docking.SetStopOffset(() => { asked++; return GsxOffset.Zero; });
        _docking.SetDestinationGate(_gate);
        _docking.RefreshStopOffset();
        Assert.Equal(1, asked);
    }

    // Threshold 5 m, no offset: the datum belongs 21.8 m behind the parking position and is brought to 3 m behind it.
    [Fact]
    public void A_stop_moved_into_gsx_s_circle_ends_without_that_claim_too()
    {
        _gate.GateDistanceThreshold = 5;
        _docking.SetStopOffset(GsxOffset.Zero);
        _docking.SetNosewheelDistance(39.22);
        Roll(-20, -3.0);
        Assert.Equal("Stop. Aligned with gate. Parking brake.", _speech.All[^1]);
        Assert.Equal(1, _completed);
    }

    // The stop is 3 m behind the parking position: "guiding to the parking position" would be the wrong place.
    [Fact]
    public void An_unknown_nosewheel_with_the_stop_behind_the_parking_position_says_where_it_guides()
    {
        _docking.SetStopOffset(new GsxOffset(-20.4, 0));
        _docking.SetNosewheelDistance(null);
        Roll(-15, -14);
        Assert.Contains("Nosewheel distance unknown, guiding to a point short of the parking position.", _speech.All[0]);
        Roll(-14, -3.0);
        Assert.Equal("Stop. Aligned with gate. Parking brake.", _speech.All[^1]);
        Assert.Equal("Parked at the stop. Guidance complete.", _docking.GetStatusAnnouncement());
    }

    // GSX brings a door to this stop. Without the aircraft's doors the nosewheel is stopped there, up to 14 m short.
    [Fact]
    public void An_unknown_door_is_said_and_docking_is_not_called_complete()
    {
        _docking.SetStopOffset(GsxOffset.ByDoor);
        Roll(-20, -19);
        Assert.EndsWith(" Door position unknown, guiding to a point short of the GSX stop.", _docking.GetStatusAnnouncement());
        Assert.Contains("Door position unknown, guiding to a point short of the GSX stop.", _speech.All[0]);
        Roll(-19, -6.75);    // 17.40 - 24.22
        Assert.Equal("Stop. Aligned with gate. Parking brake.", _speech.All[^1]);
    }

    // The aircraft then stands on the parking position, short of GSX's stop: nothing GSX called complete.
    [Fact]
    public void An_unknown_nosewheel_ends_without_the_claim_that_gsx_docking_is_complete()
    {
        _docking.SetNosewheelDistance(null);
        Roll(-15, 0);
        Assert.Equal("Stop. Aligned with gate. Parking brake.", _speech.All[^1]);
    }
}
