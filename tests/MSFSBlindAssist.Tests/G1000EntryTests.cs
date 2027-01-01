using System;
using System.Globalization;
using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// What the pilot types on the PFD's frequency, altimeter and transponder lines, the same on any
/// Windows (CORE-17): "118,7" is 118.7 under a German or a Swedish one too.
/// </summary>
public class G1000EntryTests
{
    private static void Under(string culture, Action check)
    {
        var before = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo(culture); check(); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    public static TheoryData<string> Cultures => new() { "en-US", "de-DE", "sv-SE" };

    [Theory, MemberData(nameof(Cultures))]
    public void AComFrequencyTakesAPointOrAComma(string culture) => Under(culture, () =>
    {
        foreach (string typed in new[] { "118.7", "118,7", " 118.700 " })
        {
            Assert.True(G1000Entry.TryFrequency(typed, com: true, out double mhz, out string error), typed + ": " + error);
            Assert.Equal(118.7, mhz, 6);
        }
        Assert.True(G1000Entry.TryFrequency("121,705", com: true, out double fine, out _));
        Assert.Equal(121.705, fine, 6);
    });

    [Theory, MemberData(nameof(Cultures))]
    public void AFrequencyOutsideItsBandIsRefusedAndTheBandNamed(string culture) => Under(culture, () =>
    {
        Assert.False(G1000Entry.TryFrequency("200", com: true, out _, out string error));
        Assert.Contains("COM", error);
        Assert.Contains("118.000", error);        // invariant, never "118,000" (CORE-21)
        Assert.False(G1000Entry.TryFrequency("118.7", com: false, out _, out error));
        Assert.Contains("NAV", error);
        Assert.True(G1000Entry.TryFrequency("108", com: false, out _, out _));
        Assert.True(G1000Entry.TryFrequency("117.95", com: false, out double top, out _));
        Assert.Equal(117.95, top, 6);
        Assert.False(G1000Entry.TryFrequency("tower", com: true, out _, out error));
        Assert.NotEmpty(error);
    });

    [Theory, MemberData(nameof(Cultures))]
    public void AnAltimeterSettingIsHectopascalsOrInches(string culture) => Under(culture, () =>
    {
        Assert.True(G1000Entry.TryBaro("29.92", out double inHg, out _));
        Assert.Equal(29.92, inHg, 4);
        Assert.True(G1000Entry.TryBaro("29,92", out inHg, out _));
        Assert.Equal(29.92, inHg, 4);
        Assert.True(G1000Entry.TryBaro("1013", out inHg, out _));
        Assert.Equal(29.914, inHg, 3);
        Assert.False(G1000Entry.TryBaro("900", out _, out string error));
        Assert.Contains("948", error);
        Assert.False(G1000Entry.TryBaro("27", out _, out error));
        Assert.Contains("28.00", error);
        Assert.False(G1000Entry.TryBaro("", out _, out _));
    });

    [Theory]
    [InlineData("7000", true)]
    [InlineData(" 1200", true)]
    [InlineData("0000", true)]
    [InlineData("7800", false)]
    [InlineData("700", false)]
    [InlineData("70000", false)]
    [InlineData("7a00", false)]
    public void ASquawkIsFourDigitsToSeven(string typed, bool ok)
    {
        Assert.Equal(ok, G1000Entry.TrySquawk(typed, out string code, out string error));
        if (ok) Assert.Equal(typed.Trim(), code);
        else Assert.NotEmpty(error);
    }

    [Theory]
    [InlineData("/5000", true, "5000")]
    [InlineData("/ 5000", true, "5000")]
    [InlineData("/", true, "")]
    [InlineData("5000", false, "")]
    [InlineData("/50x", false, "")]
    [InlineData("/123456", false, "")]
    public void AnAltitudeIsASlashAndUpToFiveDigits(string typed, bool ok, string digits)
    {
        Assert.Equal(ok, G1000Entry.TryAltitude(typed, out string read));
        Assert.Equal(digits, read);
    }

    [Theory]
    [InlineData("mtl ", "MTL")]
    [InlineData("k-pdk", "KPDK")]
    [InlineData("ABCDEFGH", "ABCDEF")]
    [InlineData("", "")]
    public void AnIdentIsLettersAndDigits(string typed, string ident) => Assert.Equal(ident, G1000Entry.Ident(typed));
}
