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

    // What the model writes for an attitude (IN.xml, "showing pitch/roll"), in the sim's signs:
    // PITCH_DIFF nose down positive, BANK_DIFF left positive.
    private static double PitchIndicator(double pitchDiff) => pitchDiff * 2.5 + 50;
    private static double RollIndicator(double bankDiff) => bankDiff * 0.2777 + 50;

    /// <summary>
    /// The standby horizon's bank carries PLANE BANK DEGREES's sign, positive to the LEFT (the model:
    /// ATT_GYRO_BANK_DIFF = offset + PLANE BANK DEGREES). Said the wrong way round, a pilot flying on
    /// the standby horizon rolls further into the bank.
    /// </summary>
    [Theory]
    [InlineData(20, "20 degrees bank left")]
    [InlineData(-20, "20 degrees bank right")]
    [InlineData(1.2, "1 degree bank left")]
    [InlineData(-1.2, "1 degree bank right")]
    public void TheStandbyBankIsNamedOnItsOwnSide(double bankDiff, string expected)
        => Assert.Contains(expected, Read(("DA40_STBY_GYRO_PITCH", PitchIndicator(-3)),
            ("DA40_STBY_GYRO_BANK", RollIndicator(bankDiff))));

    [Theory]
    [InlineData(-3, "attitude 3 degrees nose up")]
    [InlineData(5, "attitude 5 degrees nose down")]
    [InlineData(-1.2, "attitude 1 degree nose up,")]
    [InlineData(1.2, "attitude 1 degree nose down,")]
    public void TheStandbyPitchIsNamedTheRightWay(double pitchDiff, string expected)
        => Assert.Contains(expected, Read(("DA40_STBY_GYRO_PITCH", PitchIndicator(pitchDiff)),
            ("DA40_STBY_GYRO_BANK", RollIndicator(0))));

    /// <summary>Level is a word, never a number beside it: "2 degrees nose up, 1 degrees bank level" was
    /// said parked, with the bank at 0.6 (2026-12-30).</summary>
    [Theory]
    [InlineData(-2.04, 0.6, "attitude 2 degrees nose up, wings level.")]
    [InlineData(-2.04, -0.6, "attitude 2 degrees nose up, wings level.")]
    [InlineData(0.6, 20, "attitude nose level, 20 degrees bank left.")]
    [InlineData(0, 0, "attitude nose level, wings level.")]
    public void LevelIsSaidWithoutANumber(double pitchDiff, double bankDiff, string expected)
        => Assert.Equal(expected, Read(("DA40_STBY_GYRO_PITCH", PitchIndicator(pitchDiff)),
            ("DA40_STBY_GYRO_BANK", RollIndicator(bankDiff))));

    /// <summary>
    /// The panel rows read what the horizon draws. Seen live on the NG (2026-12-30): PITCH_DIFF -2.04
    /// and BANK_DIFF 0.33 while ATT_GYRO_REL_PITCH/_BANK, written only at the last caging, read
    /// 18.46 / 14.39.
    /// </summary>
    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void TheHorizonRowsReadWhatItDraws(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        Assert.Equal("PITCH_INDICATOR", def.GetVariables()["DA40_STBY_GYRO_PITCH"].Name);
        Assert.Equal("ROLL_INDICATOR", def.GetVariables()["DA40_STBY_GYRO_BANK"].Name);

        Assert.True(def.TryGetDisplayOverride("DA40_STBY_GYRO_PITCH", PitchIndicator(-2.04), out string pitch));
        Assert.True(def.TryGetDisplayOverride("DA40_STBY_GYRO_BANK", RollIndicator(0.33), out string bank));
        Assert.Equal("2.0 degrees", pitch);
        Assert.Equal("0.3 degrees", bank);

        Assert.True(def.TryGetDisplayOverride("DA40_STBY_GYRO_PITCH", 50.01, out string level));
        Assert.Equal("0.0 degrees", level);
    }

    /// <summary>The model topples the gyro to 1 or -1, by the way it went over.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ToppledIsSaidWhicheverWayItWentOver(double topple)
    {
        Assert.Contains("gyro TOPPLED", Read(("DA40_STBY_GYRO_TOPPLE", topple)));
        Assert.Equal("Yes, toppled", new CowsDA40Definition(DA40Variant.NG)
            .GetVariables()["DA40_STBY_GYRO_TOPPLE"].ValueDescriptions[topple]);
    }

    /// <summary>Two altimeters set apart must read apart: the standby's figure is its own needle's.</summary>
    [Fact]
    public void TheAltitudeIsTheStandbyAltimetersNotTheMainOnes()
    {
        string said = Read(("DA40_STBY_ALTITUDE", 5090), ("INDICATED_ALTITUDE", 5000));

        Assert.Contains("altitude 5090 feet", said);
        Assert.DoesNotContain("5000", said);
    }

    /// <summary>The needles carry the instrument's own error, (indicated + offset) * factor.</summary>
    [Fact]
    public void TheAltitudeCarriesTheInstrumentsOwnError()
    {
        Assert.Equal(5035.05,CowsDA40Definition.StandbyAltitudeFeet(5000, 1.002, 25), 2);

        var def = new CowsDA40Definition(DA40Variant.NG);
        var quiet = new MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer(IntPtr.Zero);
        def.ProcessSimVarUpdate("DA40_STBY_ALT_FACTOR", 1.002, quiet);
        def.ProcessSimVarUpdate("DA40_STBY_ALT_OFFSET", 25, quiet);
        Assert.True(def.TryGetDisplayOverride("DA40_STBY_ALTITUDE", 5000, out string text));
        Assert.Equal("5035 feet", text);
    }

    /// <summary>The standby airspeed is its own needle's, and never reads below zero: the XLS's
    /// figure rests at -11.</summary>
    [Fact]
    public void TheAirspeedIsTheStandbyIndicatorsNotTheG1000s()
    {
        Assert.Contains("Standby airspeed 92 knots",
            Read(("DA40_STBY_AIRSPEED", 92.3), ("DA40_AIRSPEED", 0)));
        Assert.Contains("Standby airspeed 0 knots", Read(("DA40_STBY_AIRSPEED", -11)));
        Assert.Equal("CALC_IAS", new CowsDA40Definition(DA40Variant.XLS).GetVariables()["DA40_STBY_AIRSPEED"].Name);
    }

    [Fact]
    public void NothingReadSaysSo()
        => Assert.Equal("Standby instruments not available yet", Read());
}
