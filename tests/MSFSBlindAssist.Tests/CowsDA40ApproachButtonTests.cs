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

    // DA40A-30. The VNV key flips L:XMLVAR_VNAVButtonValue; whether VNAV is on is the G1000's own state.
    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void VnvReadsTheG1000VnavStateAndSitsAfterAltitude(DA40Variant variant)
    {
        var aircraft = new CowsDA40Definition(variant);
        var def = aircraft.GetVariables()["DA40_AP_VNV"];
        Assert.Equal("WTAP_VNav_State", def.Name);
        Assert.Equal(SimVarType.LVar, def.Type);
        Assert.Equal("Vertical Navigation (VNV)", def.DisplayName);
        Assert.True(def.RenderAsButton);
        Assert.True(string.IsNullOrEmpty(def.HelpText));
        Assert.True(CowsDA40Definition.ApModeIsPress("DA40_AP_VNV"));
        // The FMA says it, so its own row never does.
        foreach (double state in new[] { 0.0, 1.0, 2.0 })
            Assert.True(CowsDA40Definition.ApModeIsSpokenByFma("DA40_AP_VNV", state));

        var panel = aircraft.GetPanelControls()["GFC 700"];
        Assert.Equal(panel.IndexOf("DA40_AP_ALT") + 1, panel.IndexOf("DA40_AP_VNV"));
    }

    [Theory]
    [InlineData("DA40_AP_VNV", 1, false)]     // enabled and off, the resting state
    [InlineData("DA40_AP_VNV", 2, true)]
    [InlineData("DA40_AP_ALT", 1, true)]
    public void VnvIsOnAtTwo(string key, double value, bool on)
        => Assert.Equal(on, CowsDA40Definition.ApRowIsOn(key, value));

    // The press is an H event down the same unique calculator route as the K events: MobiFlight drops
    // a second identical string, which SendHVar would send.
    [Fact]
    public void TheVnvPressIsAnHEvent()
    {
        Assert.Equal("(>H:AS1000_VNAV_TOGGLE)", CowsDA40Definition.ApKeyWrite("H:AS1000_VNAV_TOGGLE"));
        Assert.Equal("1 (>K:AP_ALT_HOLD)", CowsDA40Definition.ApKeyWrite("AP_ALT_HOLD"));
    }

    [Theory]
    [InlineData(null, "AP, GPS, ALT, VPTH armed", true, "")]
    [InlineData(false, "AP, GPS, ALT", true, "Off")]
    [InlineData(true, "AP, GPS, ALT, VPTH armed", true, "VPTH armed")]
    [InlineData(true, "AP, GPS, VPTH, ALTS armed", true, "VPTH")]
    [InlineData(true, "AP, GPS, VPTH, ALTV armed", true, "VPTH, ALTV armed")]
    [InlineData(true, "AP, GPS, ALTV, target 9500 FT", true, "ALTV")]
    [InlineData(true, "AP, GPS, LOC armed, VS, ALTS armed, GS/V armed, target -500 FPM down", true, "VPTH armed")]
    [InlineData(true, "AP, GPS, VS, ALTS armed, GP/V armed", true, "VPTH armed")]
    [InlineData(true, "AP, GPS, ALT", true, "On, nothing armed")]
    [InlineData(true, "", false, "On")]
    public void VnvSaysWhatTheFmaShowsForIt(bool? on, string fma, bool fresh, string expected)
        => Assert.Equal(expected, CowsDA40Definition.DescribeVnvState(on, fma, fresh));

    // Parked with no modes, turning VNAV on or off moves nothing on the FMA, and BA said nothing (heard
    // live, 2026-12-30). Said once, and never beside the FMA's own words.
    [Theory]
    [InlineData(true, false, "", true, "Vertical Navigation (VNV): On, nothing armed")]
    [InlineData(false, false, "", true, "Vertical Navigation (VNV): Off")]
    [InlineData(true, false, "AP, GPS, ALT", true, "Vertical Navigation (VNV): On, nothing armed")]
    [InlineData(true, true, "AP, GPS, ALT, VPTH armed", true, null)]      // the FMA says "VPTH armed"
    [InlineData(false, true, "AP, GPS, ALT", true, null)]                 // "VPTH disarmed"
    [InlineData(false, true, "AP, GPS, GP", true, null)]                  // a glidepath capture turned it off
    [InlineData(true, false, "AP, GPS, ALT, VPTH armed", true, null)]     // said before the state reached BA
    [InlineData(true, false, "", false, "Vertical Navigation (VNV): On")] // no read: what is armed is not known
    [InlineData(false, false, "", false, "Vertical Navigation (VNV): Off")]
    public void TheVnavStateIsSaidWhenTheFmaDoesNotShowIt(bool on, bool fmaChanged, string fma, bool rowsFresh, string? expected)
        => Assert.Equal(expected, CowsDA40Definition.VnvStateNews(on, fmaChanged, fma, rowsFresh));

    // As Approach: the state moves within a frame of the press, the FMA only when it is next read.
    [Fact]
    public void AnFmaOlderThanTheVnavStateKeepsTheLabelItHad()
    {
        Assert.Equal("Off", CowsDA40Definition.DescribeVnvState(true, "AP, GPS, ALT", true, fmaPredatesFlag: true, shownBefore: "Off"));
        Assert.Equal("Off", CowsDA40Definition.DescribeVnvState(false, "AP, GPS, ALT, VPTH armed", true, fmaPredatesFlag: true, shownBefore: "VPTH armed"));
    }

    // "GS/V" is GS for Approach and VPTH for VNV, and GPS beside GP/V is still the RNAV approach's.
    [Fact]
    public void TheApproachKeepsItsHalfOfASharedSlot()
    {
        Assert.Equal("LOC armed, GS armed", CowsDA40Definition.ApproachModesOnFma("AP, GPS, LOC armed, VS, ALTS armed, GS/V armed"));
        Assert.Equal("GPS, GP armed", CowsDA40Definition.ApproachModesOnFma("AP, GPS, VS, ALTS armed, GP/V armed"));
        Assert.Equal("Off", CowsDA40Definition.DescribeModeState("DA40_AP_NAV", true, "AP, GPS, VS, ALTS armed, GP/V armed",
            fmaFresh: true, approachOn: true));
    }

    [Theory]
    [InlineData("DA40_AP_ALT")]
    [InlineData("DA40_AP_VS")]
    [InlineData("DA40_AP_FLC")]
    [InlineData("DA40_AP_APR")]
    public void NoOtherButtonClaimsVnvsWords(string key)
    {
        const string fma = "AP, GPS, VPTH, ALTV armed";
        Assert.Equal(key == "DA40_AP_APR" ? "" : "Off", key == "DA40_AP_APR"
            ? CowsDA40Definition.ApproachModesOnFma(fma)
            : CowsDA40Definition.DescribeModeState(key, true, fma, fmaFresh: true, approachOn: false));
    }

    // A press the G1000 took moves its VNAV state even with nothing to arm; one it did not take moves nothing.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AVnvPressIsAnsweredByItsState(bool stateMoved, bool noChange)
    {
        var at = new System.DateTime(2026, 12, 30, 7, 1, 11);
        Assert.Equal(noChange, CowsDA40Definition.ApPressUnanswered(4, 4, at.AddSeconds(2), at, stateMoved));
    }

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
