using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The flight recording (VP-2): one line per visual guidance update, read back by
/// tools/VirtualPilot/analyze_vg_flight.py, so its fields, their order and their numbers must not
/// drift, on any PC culture.
/// </summary>
public class VisualGuidanceFlightRecordTests
{
    private static readonly VisualGuidanceFrameRecord Sample = new(
        T: 12.3456, Phase: "GlideslopeTracking", Lat: 47.0123456789, Lon: 8.1234567891, AltMslFt: 2345.678, AglFt: 1845.671,
        GsKt: 140.126, VsFpm: -742.456, TrackMagDeg: 89.876, HeadingMagDeg: 91.234, PitchDeg: 2.12346, BankDeg: -1.23456,
        AoaDeg: 5.01234, DesiredPitchDeg: 1.98766, DesiredBankDeg: -0.54321, TargetFpm: -745.678, AltitudeErrorFt: 12.346,
        VerticalMode: "Path", TargetDescentDeg: 3.0, TrimDeg: 5.0,
        CrossTrackNm: -0.0123456, DistanceNm: 6.1234567);

    private const string SampleLine =
        "VGREC f t=12.346 ph=GlideslopeTracking lat=47.0123457 lon=8.1234568 alt=2345.68 agl=1845.67 gs=140.13 vs=-742.46 "
        + "trk=89.88 hdg=91.23 pitch=2.1235 bank=-1.2346 aoa=5.0123 dPitch=1.9877 dBank=-0.5432 tFpm=-745.68 altErr=12.35 "
        + "vmode=Path tgtDesc=3.0000 trim=5.0000 xte=-0.01235 dist=6.12346 gsNav=0 gsErr=NaN gsAng=NaN";

    [Fact]
    public void A_frame_line_has_every_field_in_order()
    {
        Assert.Equal(SampleLine, VisualGuidanceFlightRecord.Frame(Sample));
    }

    // The sim's own glideslope needle (2026-11-09), last on the line: which NAV radio has a glideslope
    // (0: none), how far the aircraft is off it and the glideslope's angle, both in degrees as the sim gives
    // them. For the recording only, to measure where visual guidance's path sits against the sim's ILS.
    [Fact]
    public void The_record_carries_the_sims_glideslope_needle()
    {
        var withNeedle = Sample with { GsNav = 3, GsErrorDeg = -0.123456, GsAngleDeg = 3.0 };
        Assert.EndsWith(" dist=6.12346 gsNav=3 gsErr=-0.1235 gsAng=3.0000", VisualGuidanceFlightRecord.Frame(withNeedle));
    }

    private static string LastFrame(List<string> lines) => lines.Last(l => l.StartsWith("VGREC f ", StringComparison.Ordinal));

    // The manager records the lowest-numbered NAV radio that has a glideslope; with none, 0 and no numbers.
    // Guidance never uses the needle: the commands are the same with and without it.
    [Fact]
    public void The_manager_records_the_first_radio_with_a_glideslope()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(6.0, 0, 0);
        rig.UpdateAt(0);
        Assert.EndsWith(" gsNav=0 gsErr=NaN gsAng=NaN", LastFrame(lines));

        rig.Needle(nav: 3, hasGlideslope: true, errorDeg: 0.25, angleDeg: 3.0);
        rig.FlyFor(1, 30);
        Assert.EndsWith(" gsNav=3 gsErr=0.2500 gsAng=3.0000", LastFrame(lines));
        double bank = rig.Bank, pitch = rig.Pitch;

        rig.Needle(nav: 1, hasGlideslope: true, errorDeg: -0.1, angleDeg: 3.5);
        rig.FlyFor(1, 30);
        Assert.EndsWith(" gsNav=1 gsErr=-0.1000 gsAng=3.5000", LastFrame(lines));
        Assert.Equal(bank, rig.Bank, 6);
        Assert.Equal(pitch, rig.Pitch, 6);

        rig.Needle(nav: 1, hasGlideslope: false, errorDeg: 0, angleDeg: 0);
        rig.Needle(nav: 3, hasGlideslope: false, errorDeg: 0, angleDeg: 0);
        rig.FlyFor(1, 30);
        Assert.EndsWith(" gsNav=0 gsErr=NaN gsAng=NaN", LastFrame(lines));
    }

    // The four needle requests and their definitions are found by adding the radio's number to the first
    // id (SimConnectManager.Monitoring.cs, Setup.cs, Dispatch.cs), so the four must stay in a row, each named.
    [Fact]
    public void The_four_needle_request_ids_are_named_and_in_a_row()
    {
        Assert.Equal(4, MSFSBlindAssist.SimConnect.SimConnectManager.GlideslopeNeedleRadioCount);
        for (int nav = 1; nav <= 4; nav++)
        {
            int request = (int)MSFSBlindAssist.SimConnect.SimConnectManager.DATA_REQUESTS.REQUEST_GLIDESLOPE_NEEDLE_1 + nav - 1;
            int definition = (int)MSFSBlindAssist.SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GLIDESLOPE_NEEDLE_1 + nav - 1;
            Assert.Equal($"REQUEST_GLIDESLOPE_NEEDLE_{nav}",
                Enum.GetName(typeof(MSFSBlindAssist.SimConnect.SimConnectManager.DATA_REQUESTS), request));
            Assert.Equal($"DEF_GLIDESLOPE_NEEDLE_{nav}",
                Enum.GetName(typeof(MSFSBlindAssist.SimConnect.SimConnectManager.DATA_DEFINITIONS), definition));
        }
    }

    // A radio the sim has no such number for is ignored, never an error: the recording must not disturb guidance.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void A_radio_number_outside_one_to_four_is_ignored(int nav)
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(6.0, 0, 0);
        rig.Needle(nav, hasGlideslope: true, errorDeg: 0.25, angleDeg: 3.0);
        rig.UpdateAt(0);
        Assert.EndsWith(" gsNav=0 gsErr=NaN gsAng=NaN", LastFrame(lines));
    }

    // Stage 5: the vertical mode, the target descent angle and the learned trim follow the height error.
    [Fact]
    public void The_record_carries_the_vertical_mode()
    {
        Assert.Contains(" altErr=12.35 vmode=Path tgtDesc=3.0000 trim=5.0000 xte=", VisualGuidanceFlightRecord.Frame(Sample));
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    public void Record_lines_are_culture_invariant(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            string line = VisualGuidanceFlightRecord.Frame(Sample);
            Assert.Equal(SampleLine, line);
            Assert.DoesNotContain(',', line);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // Airspeed, flaps, gear and wind (2026-12-21), a line of its own about once a second, so it does not
    // swell the frame lines. For the recording only: the commands are the same with and without it.
    [Theory]
    [InlineData("en-US")]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    public void The_record_carries_the_aircrafts_state_in_any_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var lines = new List<string>();
            var rig = new VisualGuidanceTestRig(record: lines.Add);
            rig.Place(6.0, 0.1, 0);
            rig.UpdateAt(0);
            rig.FlyFor(1, 30);
            double bank = rig.Bank, pitch = rig.Pitch;

            rig.AircraftState(airspeedKt: 138.46, flapsHandleIndex: 3, flapsAngleDeg: 20.04, gearPercent: 100, windKt: 12.25, windFromTrueDeg: 310.4);
            Assert.Equal("VGREC state t=1.000 ias=138.5 flapIdx=3 flapDeg=20.0 gear=100 windKt=12.3 windFrom=310", lines[^1]);
            Assert.Equal(bank, rig.Bank, 9);
            Assert.Equal(pitch, rig.Pitch, 9);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // A reading that arrives after visual guidance went off writes nothing after the last line.
    [Fact]
    public void No_state_line_follows_the_stop_line()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(6.0, 0, 0);
        rig.UpdateAt(0);
        rig.Stop();
        rig.AircraftState(138, 3, 20, 100, 12, 310);
        Assert.StartsWith("VGREC stop ", lines[^1]);
    }

    // A log a pilot sends in says which aircraft, simulator and version flew it. They are on the last line too:
    // the file rotates, so a long approach loses its first line (the flight of 2026-11-07 did).
    [Fact]
    public void The_first_and_the_last_line_name_the_aircraft_the_simulator_and_the_version()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(6.0, 0, 0);
        rig.UpdateAt(0);
        rig.Stop();

        string expected = " ac=Test_Aircraft_1 sim=FS2024 ver=" + AppVersion.DisplayString.Replace(' ', '_');
        Assert.StartsWith("VGREC start ", lines[0]);
        Assert.EndsWith(expected, lines[0]);
        Assert.StartsWith("VGREC stop t=", lines[^1]);
        Assert.EndsWith(expected, lines[^1]);
    }

    // The harness gives no aircraft and no simulator; each field still reads as one word.
    [Fact]
    public void An_unnamed_aircraft_is_a_dash()
    {
        Assert.Equal("VGREC stop t=1.500 ac=- sim=- ver=10.1.3", VisualGuidanceFlightRecord.Stop(1.5, "", "", "10.1.3"));
    }

    [Fact]
    public void Activation_updates_speech_and_stop_are_all_recorded()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(8, 1.0, 0);
        rig.UpdateAt(0);
        rig.FlyFor(6, 30);   // past the 5.4 s the activation and "Vectoring to final" hold the bank callouts (VG-21)
        rig.Stop();

        Assert.StartsWith("VGREC start apt=ZZVG rwy=09", lines[0]);
        Assert.Equal(181, lines.Count(l => l.StartsWith("VGREC f ", StringComparison.Ordinal)));
        var bankCallout = new Regex(@"^VGREC say t=\S+ imm=1 text=\d+ (left|right)$", RegexOptions.CultureInvariant);
        Assert.Contains(lines, l => bankCallout.IsMatch(l));
        Assert.StartsWith("VGREC stop", lines[^1]);
    }
}
