using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// DA40A-28: Approach is a push button that reads the G1000's own approach flag. Measured on the
/// ground: with LOC and GS armed, the CDI to GPS drops both while L:WTAP_Garmin_Approach_Mode_On
/// stays 1, and AP_APR_HOLD_ON is then refused; the plain AP_APR_HOLD clears the flag on one press
/// and arms on the next.
/// </summary>
public class CowsDA40ApproachButtonTests
{
    [Fact]
    public void ApproachReadsTheG1000FlagAndRendersAsAButton()
    {
        var def = new CowsDA40Definition(DA40Variant.NG).GetVariables()["DA40_AP_APR"];
        Assert.Equal("WTAP_Garmin_Approach_Mode_On", def.Name);
        Assert.Equal(SimVarType.LVar, def.Type);
        Assert.Equal("number", def.Units);
        Assert.True(def.RenderAsButton);
    }

    [Theory]
    [InlineData("ROL, LOC armed, PIT, ALTS armed, GS armed", "LOC armed, GS armed")]
    [InlineData("AP, LOC, GS", "LOC, GS")]
    [InlineData("ROL, PIT, ALTS armed", "")]
    [InlineData("AP, GPS, ALT", "")]
    [InlineData("AP, GPS, PIT, GP armed", "GPS, GP armed")]
    [InlineData("AP, BC, ALT, target 2000 FT", "BC")]
    [InlineData("", "")]
    [InlineData("off", "")]
    public void TheFmaApproachModesAreTheApproachOnesOnly(string fma, string expected)
        => Assert.Equal(expected, CowsDA40Definition.ApproachModesOnFma(fma));

    [Theory]
    [InlineData(null, "ROL", true, "")]
    [InlineData(0.0, "ROL, LOC armed", true, "Off")]
    [InlineData(1.0, "ROL, LOC armed, PIT, GS armed", true, "LOC armed, GS armed")]
    [InlineData(1.0, "ROL, PIT, ALTS armed", true, "On, nothing armed")]
    // An FMA not read lately never reports a false "nothing armed".
    [InlineData(1.0, "", false, "On")]
    [InlineData(1.0, "ROL, PIT", false, "On")]
    public void TheButtonSaysWhatTheG1000HasArmed(double? flag, string fma, bool fresh, string expected)
        => Assert.Equal(expected, CowsDA40Definition.DescribeApproachState(flag, fma, fresh));

    // The mode buttons are labelled from the FMA, never the stock row: AUTOPILOT NAV1 LOCK reads 0
    // with LOC/BC armed and 1 with GPS armed (measured).
    [Theory]
    [InlineData("DA40_AP_NAV", false, "AP, HDG, BC armed, PIT, ALTS armed", false, "BC armed")]
    [InlineData("DA40_AP_NAV", true, "AP, HDG, GPS armed, PIT, ALTS armed", false, "GPS armed")]
    [InlineData("DA40_AP_NAV", true, "AP, GPS, PIT", false, "GPS")]
    // With the approach flag on, LOC is Approach's, not NAV's.
    [InlineData("DA40_AP_NAV", false, "ROL, LOC armed, PIT, GS armed", true, "Off")]
    [InlineData("DA40_AP_HDG", true, "AP, HDG, PIT", false, "HDG")]
    [InlineData("DA40_AP_HDG", false, "AP, ROL, PIT", false, "Off")]
    [InlineData("DA40_AP_BC", false, "HDG, BC armed, PIT", false, "BC armed")]
    [InlineData("DA40_AP_ALT", true, "ROL, ALT", false, "ALT")]
    [InlineData("DA40_AP_VS", true, "ROL, VS, ALTS armed, target -500 FPM", false, "VS")]
    [InlineData("DA40_AP_FLC", false, "ROL, PIT, ALTS armed", false, "Off")]
    [InlineData("DA40_AP_FLC", true, "off", false, "Off")]
    public void TheModeButtonsSayWhatTheFmaShows(string key, bool row, string fma, bool approachOn, string expected)
        => Assert.Equal(expected, CowsDA40Definition.DescribeModeState(key, row, fma, fmaFresh: true, approachOn));

    // Navigation keeps the lateral modes the approach is not using, or GPS flying with LOC and GS
    // armed for an ILS would read "Navigation mode: Off".
    [Theory]
    [InlineData("AP, GPS, LOC armed, ALT, GS armed", "GPS")]
    [InlineData("AP, GPS, ALT", "GPS")]                  // the flag left on with nothing armed
    [InlineData("AP, GPS, ALT, GP armed", "Off")]         // an RNAV approach: its GPS is the approach's
    [InlineData("AP, BC, ALT", "Off")]                    // a back course approach
    public void WithTheApproachOnNavigationKeepsWhatTheApproachIsNotUsing(string fma, string expected)
        => Assert.Equal(expected, CowsDA40Definition.DescribeModeState("DA40_AP_NAV", true, fma,
            fmaFresh: true, approachOn: true));

    // The flag moves within a frame of the press, the FMA only when it is next read. In between,
    // the label must not say "On, nothing armed" over an approach being armed.
    [Fact]
    public void AnFmaOlderThanTheFlagKeepsTheLabelItHad()
        => Assert.Equal("Off", CowsDA40Definition.DescribeApproachState(1, "ROL, PIT", fmaFresh: true,
            fmaPredatesFlag: true, shownBefore: "Off"));

    [Fact]
    public void AnFmaOlderThanTheFlagWithNoLabelYetSaysOn()
        => Assert.Equal("On", CowsDA40Definition.DescribeApproachState(1, "ROL, PIT", fmaFresh: true,
            fmaPredatesFlag: true, shownBefore: null));

    [Fact]
    public void TheFlagGoingOffIsOffAtOnce()
        => Assert.Equal("Off", CowsDA40Definition.DescribeApproachState(0, "ROL, LOC armed, PIT, GS armed",
            fmaFresh: true, fmaPredatesFlag: true, shownBefore: "LOC armed, GS armed"));

    [Fact]
    public void AModeButtonWithoutAFreshFmaFallsBackToItsRow()
    {
        Assert.Equal("On", CowsDA40Definition.DescribeModeState("DA40_AP_HDG", true, "", false, false));
        Assert.Equal("", CowsDA40Definition.DescribeModeState("DA40_AP_HDG", null, "", false, false));
    }

    [Fact]
    public void ARefusedPressSaysNoChangeEvenWhenTheFmaMoved()
    {
        // The flight director came on with the refused press: the FMA moved, the flag did not.
        Assert.Equal("Approach Mode: no change", CowsDA40Definition.ApproachPressAnswer(0, 0));
    }

    // A press that moved the flag leaves the saying to the flag's own announcement, which also
    // covers a press on a hardware panel, which BA never sees.
    [Fact]
    public void APressThatMovedTheFlagLeavesItToTheFlag()
        => Assert.Null(CowsDA40Definition.ApproachPressAnswer(1, 0));

    [Fact]
    public void AFlagNotYetReadSaysNothing()
        => Assert.Null(CowsDA40Definition.ApproachPressAnswer(null, 1));

    [Fact]
    public void ClearingAStuckFlagIsSpokenBecauseTheFmaShowsNothing()
        => Assert.Equal("Approach Mode: Off",
            CowsDA40Definition.ApproachFlagNews(on: false, "", "", rowsFresh: true));

    [Fact]
    public void AnArmTheFmaShowsIsLeftToTheFma()
        => Assert.Null(CowsDA40Definition.ApproachFlagNews(on: true, "", "LOC armed, GS armed", rowsFresh: true));

    [Fact]
    public void WithoutFreshRowsTheFlagIsTheAnswer()
        => Assert.Equal("Approach Mode: On",
            CowsDA40Definition.ApproachFlagNews(on: true, "", "", rowsFresh: false));

    // The go-around button is on the power lever (AFM supplement A30), a press like the mode keys: the
    // FMA is its one announcement and its label.
    [Theory]
    [InlineData("GA, GA, ALTS armed", "GA")]
    [InlineData("TO, TO", "TO")]
    [InlineData("AP, HDG, ALT", "Off")]
    public void GoAroundSaysWhatTheFmaShows(string fma, string expected)
        => Assert.Equal(expected, CowsDA40Definition.DescribeModeState("DA40_AP_TOGA", null, fma, fmaFresh: true, approachOn: false));

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void GoAroundIsOnThePowerLeverAndOnlyTheFmaSpeaksIt(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        var panels = def.GetPanelControls();
        Assert.Contains("DA40_AP_TOGA", panels["Power and Levers"]);
        Assert.DoesNotContain("DA40_AP_TOGA", panels["GFC 700"]);
        Assert.True(CowsDA40Definition.ApModeIsPress("DA40_AP_TOGA"));
        Assert.True(CowsDA40Definition.ApModeIsSpokenByFma("DA40_AP_TOGA_ACTIVE", 1));
        Assert.True(def.GetVariables()["DA40_AP_TOGA_ACTIVE"].ExcludeFromMonitorManager);
    }

    // The real AP and FD keys are GFC 700 keys like the modes, so both are buttons on that panel. A
    // combo for the master would keep showing "On" over a refused engage. Never copy the director
    // to a second panel (DA40A-4).
    [Fact]
    public void TheMasterAndFlightDirectorAreButtonsOnTheGfc700Panel()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var vars = def.GetVariables();
        Assert.True(vars["DA40_AP_MASTER"].RenderAsButton);
        Assert.True(vars["DA40_AP_FD"].RenderAsButton);
        var panels = def.GetPanelControls();
        Assert.Contains("DA40_AP_FD", panels["GFC 700"]);
        Assert.DoesNotContain("DA40_AP_FD", panels["Flight Director"]);
    }
}
