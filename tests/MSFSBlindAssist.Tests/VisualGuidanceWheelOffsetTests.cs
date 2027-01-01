using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Each aircraft's wheel offset (<c>VisualGuidanceProfile.FlareAltitudeBiasFt</c>): how far the main wheels
/// hang below the flight model's datum, gear fully extended. The sim's height is the datum's, so visual
/// guidance and the landing flare assist subtract this to time the flare by the wheels.
///
/// The numbers are read, not estimated: from each add-on's <c>flight_model.cfg</c>, the lowest main wheel's
/// contact point at 3° of pitch (−vertical × cos 3° − longitudinal × sin 3°), rounded to a foot
/// (2026-11-09; docs/visual-guidance.md, "Reading the wheel offset"). The method was checked on the Fenix,
/// whose three recorded touchdowns read 10.0 to 10.8 ft where its file gives 10.4 to 10.7. Until then the
/// A320s had an estimated 12, the A330 30 and the MD-11 35, the PMDG 777 a 40 its own three tuning runs did
/// not agree on (they imply 20, 30 and 40), and the A380, the 787 and both 737s the A320's 12.
///
/// A new value comes from the aircraft's file the same way, or from a recorded landing (the recording's last
/// height before the stop), never from a guess.
/// </summary>
public class VisualGuidanceWheelOffsetTests
{
    [Theory]
    [InlineData(typeof(FenixA320Definition), 11)]       // 10.7: the A320, CFM and IAE, sharklets and wingtip fences
    [InlineData(typeof(FlyByWireA320Definition), 11)]   // 10.6
    [InlineData(typeof(FlyByWireA380Definition), 16)]   // 16.0, the body gear
    [InlineData(typeof(PMDG777Definition), 16)]         // 15.8: the 777-300ER
    [InlineData(typeof(PMDG737Definition), 10)]         // 9.9: the -800 and the -900, every variant of each
    [InlineData(typeof(IFly737MAXDefinition), 13)]      // 13.0: all four MAX 8 variants
    [InlineData(typeof(HeadwindA330Definition), 19)]    // 18.6, read by danielw97
    [InlineData(typeof(TFDiMD11Definition), 19)]        // 19.0, read by danielw97
    [InlineData(typeof(HorizonSim787Definition), 18)]   // 17.9, read by danielw97
    [InlineData(typeof(IniBuildsA350Definition), 18)]   // 18.0 the A350-900 and the ULR, 17.8 the A350-1000 (2026-12-22)
    [InlineData(typeof(MSFSBlindAssist.Aircraft.Citation680.SkywardC680Definition), 4)]   // 4.2, package 1.0.7 (2026-12-26)
    public void The_wheel_offset_is_the_one_read_from_the_aircrafts_files(Type definition, double expectedFt)
    {
        var aircraft = (IAircraftDefinition)Activator.CreateInstance(definition)!;
        try
        {
            Assert.Equal(expectedFt, aircraft.GetVisualGuidanceProfile().FlareAltitudeBiasFt);
        }
        finally
        {
            (aircraft as IDisposable)?.Dispose();
        }
    }

    // An aircraft with no number of its own yet keeps the default, which the test rig and the approach
    // harness are built on.
    [Fact]
    public void An_aircraft_without_its_own_number_gets_12()
        => Assert.Equal(12.0, new VisualGuidanceProfile().FlareAltitudeBiasFt);
}
