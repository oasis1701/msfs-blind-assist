using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// How fast the desired tone may move: 2.5° a second in pitch and 3° a second in bank on every airliner
/// (<c>VisualGuidanceProfile.MaxPitchRateDegPerSec</c>, <c>MaxBankRateDegPerSec</c>). These are the values
/// the approach harness measured the redesign with and the owner flew on the Fenix. The bank rate also
/// sizes the room a turn takes (<c>VisualGuidanceJoin.TurnOntoCut</c>).
///
/// Until 2026-11-09 the A330, the 777 and the MD-11 had 2.0 in pitch and the A330 2.5 in bank, guesses
/// that a heavier aircraft wants a slower tone; none was measured. In three recorded Fenix flights the
/// desired pitch moved at 2.0° a second or faster for 2 s of 2,251, so the pitch guesses changed nothing
/// to hear; the desired bank moved at 2.5° a second or faster for a fifth of the vectoring time, so the
/// A330's rolled every turn in more slowly than anything measured. The owner set them back.
///
/// An aircraft gets a different rate when the harness has measured it at that rate, as a light aircraft
/// may need, never from a guess.
/// </summary>
public class VisualGuidanceToneRateTests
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
    public void Every_airliners_tone_moves_at_the_measured_rates(Type definition)
    {
        var aircraft = (IAircraftDefinition)Activator.CreateInstance(definition)!;
        try
        {
            var profile = aircraft.GetVisualGuidanceProfile();
            Assert.Equal(2.5, profile.MaxPitchRateDegPerSec);
            Assert.Equal(3.0, profile.MaxBankRateDegPerSec);
        }
        finally
        {
            (aircraft as IDisposable)?.Dispose();
        }
    }
}
