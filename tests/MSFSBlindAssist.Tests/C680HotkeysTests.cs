using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680's output readouts (SkywardC680Definition.Hotkeys.cs): their words come from the rows' own definitions
/// (the Flap Selector's positions, the Transponder Mode's words, the squawk's own display), never a copy typed again,
/// and read the same under a comma-decimal culture (CORE-21).
/// </summary>
public class C680HotkeysTests
{
    private static readonly SkywardC680Definition Def = new();

    [Theory]
    [InlineData(0.0, 0.0, "Flaps up, 0 degrees")]
    [InlineData(1.0, 7.0, "Flaps 1, 7 degrees")]
    [InlineData(3.0, 35.0, "Flaps full, 35 degrees")]
    public void TheFlapsReadoutSaysTheSelectorsOwnPosition(double selector, double degrees, string expected)
        => UnderCulture("de-DE", () => Assert.Equal(expected, Def.FlapsReadout(selector, degrees)));

    [Fact]
    public void TheFlapsReadoutWithTheSelectorUnread()
        => Assert.Equal("Flaps not yet read, not read degrees", Def.FlapsReadout(null, null));

    [Fact]
    public void EveryFlapPositionHasItsWord()
    {
        foreach (var (value, word) in Def.GetVariables()[SkywardC680Definition.FlapsKey].ValueDescriptions)
            Assert.StartsWith($"Flaps {word.ToLowerInvariant()},", Def.FlapsReadout(value, 0));
    }

    [Theory]
    [InlineData(4608.0, 4.0, "Squawk 1200, alt")]       // BCD 0x1200
    [InlineData(28672.0, 1.0, "Squawk 7000, standby")]  // BCD 0x7000
    [InlineData(0.0, null, "Squawk 0000")]
    public void TheSquawkReadoutSaysTheCodeAndTheModesOwnWord(double bcd, double? mode, string expected)
        => UnderCulture("sv-SE", () => Assert.Equal(expected, Def.SquawkReadout(bcd, mode)));

    [Fact]
    public void TheSquawkReadoutBeforeTheCodeIsRead()
        => Assert.Equal("Squawk not yet read", Def.SquawkReadout(null, 4));

    // The readout and the panel row show the code one way: the row's own display override.
    [Fact]
    public void TheSquawkReadoutUsesTheRowsOwnDisplay()
    {
        Assert.True(Def.TryGetDisplayOverride(SkywardC680Definition.SquawkKey, 0x2471, out var shown));
        Assert.Equal($"Squawk {shown}", Def.SquawkReadout(0x2471, null));
    }

    private static void UnderCulture(string name, Action action)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try { action(); }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
