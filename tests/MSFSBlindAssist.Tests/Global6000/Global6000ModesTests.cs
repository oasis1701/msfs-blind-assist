using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Working Title FMA codes measured on the Global in flight (2026-12-11, docs/global-6000.md)
/// and the autothrottle mode strings, as spoken words.
/// </summary>
public sealed class Global6000ModesTests
{
    [Theory]
    [InlineData(1, "Roll")]
    [InlineData(3, "FMS")]
    [InlineData(4, "Heading")]
    [InlineData(6, "Localizer")]
    [InlineData(7, "Back course")]
    [InlineData(11, "Go-around")]
    public void Lateral_KnownCodes(double code, string name) => Assert.Equal(name, Global6000Modes.Lateral(code));

    [Theory]
    [InlineData(2, "Vertical speed")]
    [InlineData(3, "Flight level change")]
    [InlineData(4, "Altitude hold")]
    [InlineData(7, "Glideslope")]
    [InlineData(10, "Go-around")]
    public void Vertical_KnownCodes(double code, string name) => Assert.Equal(name, Global6000Modes.Vertical(code));

    [Theory]
    [InlineData("SPD", "Speed")]
    [InlineData("GA", "Go-around thrust")]
    [InlineData("OFF", "Off")]
    public void Autothrottle_KnownModes(string mode, string name) => Assert.Equal(name, Global6000Modes.Autothrottle(mode));

    [Fact]
    public void UnknownCodes_GiveNull()
    {
        Assert.Null(Global6000Modes.Lateral(99));
        Assert.Null(Global6000Modes.Vertical(99));
        Assert.Null(Global6000Modes.Autothrottle("WHAT"));
        Assert.Null(Global6000Modes.Autothrottle(null));
    }
}
