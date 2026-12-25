using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Defects the 2026-12-06 C680 code review found, pinned so they stay fixed.</summary>
public class C680ReviewFixTests
{
    [Fact]
    public void AltimeterRangeMessageNamesTheRangeTheValidatorTakes()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Enter 948 to 1084 hPa, 28.00 to 32.01 inches, or std", SkywardC680Definition.BaroRangeMessage);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // The spoken Mmo was made culture-proof in this range; nothing ran it under a comma-decimal culture.
    [Fact]
    public void SpeedLimitsSpeakAPointUnderGermanCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal($"Vmo {C680Speeds.Vmo} knots, Mmo 0.80", C680Speeds.ComposeLimits());
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
