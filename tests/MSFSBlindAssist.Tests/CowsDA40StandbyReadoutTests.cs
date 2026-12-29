using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Output Alt+I on the DA40: the four standby instruments, each from its own needle.</summary>
public class CowsDA40StandbyReadoutTests
{
    private static string Read(params (string Key, double Value)[] cache)
    {
        var values = cache.ToDictionary(c => c.Key, c => c.Value);
        return new CowsDA40Definition(DA40Variant.NG)
            .StandbyInstrumentsReadout(key => values.TryGetValue(key, out double v) ? v : null);
    }

    /// <summary>
    /// The standby horizon's bank carries PLANE BANK DEGREES's sign, positive to the LEFT (the model:
    /// ATT_GYRO_BANK_DIFF = offset + PLANE BANK DEGREES). Said the wrong way round, a pilot flying on
    /// the standby horizon rolls further into the bank.
    /// </summary>
    [Theory]
    [InlineData(20, "20 degrees bank left")]
    [InlineData(-20, "20 degrees bank right")]
    [InlineData(0, "0 degrees bank level")]
    public void TheStandbyBankIsNamedOnItsOwnSide(double gyroBank, string expected)
        => Assert.Contains(expected, Read(("DA40_STBY_GYRO_PITCH", 3), ("DA40_STBY_GYRO_BANK", gyroBank)));

    /// <summary>Two altimeters set apart must read apart: the standby's figure is its own needle's.</summary>
    [Fact]
    public void TheAltitudeIsTheStandbyAltimetersNotTheMainOnes()
    {
        string said = Read(("DA40_STBY_ALTITUDE", 5090), ("INDICATED_ALTITUDE", 5000));

        Assert.Contains("altitude 5090 feet", said);
        Assert.DoesNotContain("5000", said);
    }

    [Fact]
    public void NothingReadSaysSo()
        => Assert.Equal("Standby instruments not available yet", Read());
}
