using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>The Ctrl+P and Ctrl+H mode buttons read their mode from the FMA's slot texts (user, 2026-12-11), as the DA40's.</summary>
public class C680ModeButtonStateTests
{
    private static string Key(string name) => C680ModeButtons.AutopilotWindow.Single(b => b.Name == name).Key;

    private static C680FmaReading Fma(string latActive = "", string latArmed = "", string vActive = "", string vArmed = "", string apprArmed = "")
        => new("", "", latActive, latArmed, vActive, vArmed, apprArmed, false);

    [Fact]
    public void TheApproachButtonSaysLocAndGsArmedThenBothCaptured()
    {
        string remembered = "";
        var armed = Fma("LOC", "", "ALT", "", "GS");
        remembered = C680ModeButtons.ApproachVertical(remembered, armed, approachOn: true);
        Assert.Equal("LOC, GS armed", C680ModeButtons.StateFromFma(Key("APR"), armed, true, remembered));

        var captured = Fma("LOC", "", "GS");
        remembered = C680ModeButtons.ApproachVertical(remembered, captured, approachOn: true);
        Assert.Equal("LOC, GS", C680ModeButtons.StateFromFma(Key("APR"), captured, true, remembered));

        Assert.Equal("LOC armed, GS armed", C680ModeButtons.StateFromFma(Key("APR"), Fma("HDG", "LOC", "PIT", "", "GS"), true, "GS"));
        Assert.Equal("", C680ModeButtons.ApproachVertical("GS", captured, approachOn: false));
    }

    [Fact]
    public void AVerticalModeTheApproachNeverArmedIsNotTheApproachButtons()
        => Assert.Equal("LOC", C680ModeButtons.StateFromFma(Key("APR"), Fma("LOC", "", "VS"), true, "GS"));

    [Fact]
    public void NavAndBcSayTheLateralModeArmedFirst()
    {
        Assert.Equal("FMS armed", C680ModeButtons.StateFromFma(Key("NAV"), Fma("HDG", "FMS", "ALT"), false, ""));
        Assert.Equal("FMS", C680ModeButtons.StateFromFma(Key("NAV"), Fma("FMS", "", "ALT"), false, ""));
        Assert.Equal("", C680ModeButtons.StateFromFma(Key("NAV"), Fma("LOC"), true, ""));
        Assert.Equal("BC armed", C680ModeButtons.StateFromFma(Key("BC"), Fma("HDG", "BC"), false, ""));
    }

    [Fact]
    public void AltSaysTheModeItHoldsOrCaptures()
    {
        Assert.Equal("ALTS", C680ModeButtons.StateFromFma(Key("ALT"), Fma("FMS", "", "ALTS"), false, ""));
        Assert.Equal("ALT", C680ModeButtons.StateFromFma(Key("ALT"), Fma("FMS", "", "ALT"), false, ""));
    }

    [Fact]
    public void OtherButtonsKeepTheirRowWords()
    {
        foreach (var name in new[] { "HDG", "VS", "FLC", "AP", "YD" })
            Assert.Equal("", C680ModeButtons.StateFromFma(Key(name), Fma("HDG", "", "VS"), false, ""));
    }
}
