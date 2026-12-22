using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The two tones sound the same on every aircraft: 200 to 800 Hz over 6° of pitch each way (50 Hz a
/// degree) and the full pan at 10° of bank. How the tones sound is the pilot's ear, not a property of the
/// aircraft, so no aircraft sets its own.
///
/// Until 2026-11-09 the PMDG 777 and the TFDi MD-11 spread the pitch tone over 10° (30 Hz a degree),
/// chosen on the 777 in May 2026 because 6° sounded too dissonant at the tenth-of-a-degree errors of a
/// stabilized approach. The owner set every aircraft to the 6° flown on the Fenix "for now": the tones
/// themselves are to be redesigned, and the range is decided again then, for all aircraft at once. In three
/// recorded Fenix flights the pitch stayed inside 6° but for 3.7 s of 2,265.
/// </summary>
public class VisualGuidanceToneSoundTests
{
    [Theory]
    [InlineData(typeof(FenixA320Definition))]
    [InlineData(typeof(FlyByWireA320Definition))]
    [InlineData(typeof(HeadwindA330Definition))]
    [InlineData(typeof(FlyByWireA380Definition))]
    [InlineData(typeof(PMDG777Definition))]
    [InlineData(typeof(PMDG737Definition))]
    [InlineData(typeof(IFly737MAXDefinition))]
    [InlineData(typeof(TFDiMD11Definition))]
    [InlineData(typeof(HorizonSim787Definition))]
    [InlineData(typeof(IniBuildsA350Definition))]
    public void The_tones_sound_the_same_on_every_aircraft(Type definition)
    {
        var aircraft = (IAircraftDefinition)Activator.CreateInstance(definition)!;
        try
        {
            var profile = aircraft.GetVisualGuidanceProfile();
            Assert.Equal(6.0, profile.TonePitchRangeDeg);
            Assert.Equal(10.0, profile.ToneBankRangeDeg);
            Assert.Equal(200f, profile.ToneMinFrequencyHz);
            Assert.Equal(800f, profile.ToneMaxFrequencyHz);
        }
        finally
        {
            (aircraft as IDisposable)?.Dispose();
        }
    }
}
