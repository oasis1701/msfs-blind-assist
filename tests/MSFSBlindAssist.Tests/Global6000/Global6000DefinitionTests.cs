using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global's write path: the L:var + H: event pair, the altitude write, the momentary holds
/// and the controls that take a stock K: event instead (measured in flight, docs/global-6000.md).
/// </summary>
public sealed class Global6000DefinitionTests : IDisposable
{
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _previousCulture;

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void SwitchRpn_IsInvariant_UnderCommaCultures(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);

        Assert.Equal("2 (>L:KNOB_ICE_WING) (>H:KNOB_ICE_WING)",
            IniBuildsGlobal6000Definition.SwitchRpn("KNOB_ICE_WING", 2));
        Assert.Equal("0.5 (>L:X) (>H:X)", IniBuildsGlobal6000Definition.SwitchRpn("X", 0.5));
        Assert.StartsWith("-1 (>L:", IniBuildsGlobal6000Definition.SwitchRpn("INI_LEVER_FIRE_ENG_L_TURN", -1));
    }

    [Fact]
    public void AltitudeSetRpn_RoundsAndIsInvariant()
    {
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        Assert.Equal("7050 (>A:AUTOPILOT ALTITUDE LOCK VAR, feet)",
            IniBuildsGlobal6000Definition.AltitudeSetRpn(7049.6));
    }

    [Fact]
    public void MomentaryHold_Table()
    {
        var press = new SimVarDefinition { Name = "BUTTON_ISI_STD", IsMomentary = true };
        var cvr = new SimVarDefinition { Name = "BUTTON_CVR_TEST", IsMomentary = true };

        Assert.Equal((250, 0.0), IniBuildsGlobal6000Definition.MomentaryHold("BUTTON_ISI_STD", 1, press));
        Assert.Equal((2000, 0.0), IniBuildsGlobal6000Definition.MomentaryHold("BUTTON_CVR_TEST", 1, cvr));
        Assert.Equal((1000, 1.0), IniBuildsGlobal6000Definition.MomentaryHold("TOGGLE_L_TEMP", 0, null));
        Assert.Equal((1000, 1.0), IniBuildsGlobal6000Definition.MomentaryHold("TOGGLE_L_TEMP", 2, null));
        Assert.Null(IniBuildsGlobal6000Definition.MomentaryHold("TOGGLE_L_TEMP", 1, null));
        // The APU springs from START back to RUN by itself: a release write of RUN cuts the
        // start short (measured 2026-12-11), so START is never held and released.
        Assert.Null(IniBuildsGlobal6000Definition.MomentaryHold("KNOB_APU", 2, null));
    }

    [Fact]
    public void MaxHold_FitsInsideEchoWindow()
    {
        // MainForm's UiSetEchoSuppressMs is 3000 ms and its wrap matches on time only (CORE-9):
        // a release written inside it is never announced as an outside change.
        Assert.True(IniBuildsGlobal6000Definition.TestHoldMs < 3000);
        Assert.True(IniBuildsGlobal6000Definition.SpringHoldMs < 3000);
        Assert.True(IniBuildsGlobal6000Definition.PressHoldMs < 3000);
    }

    [Fact]
    public void KEventRpn_NullForUnmappedKey()
    {
        Assert.Null(IniBuildsGlobal6000Definition.KEventRpn("KNOB_ICE_WING", 1));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void KEventRpn_IsInvariant_ForMappedKey(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);

        // TOGA is the stock go-around event: the thrust lever's H: event registers but flies no
        // go-around (measured in flight 2026-12-11).
        Assert.Equal("1 (>K:AUTO_THROTTLE_TO_GA)", IniBuildsGlobal6000Definition.KEventRpn("FCP_TOGA", 1));
        Assert.Equal("0.5 (>K:AUTO_THROTTLE_TO_GA)", IniBuildsGlobal6000Definition.KEventRpn("FCP_TOGA", 0.5));
    }

    [Fact]
    public void KEventWrites_UseTheMeasuredStockEvents()
    {
        var map = IniBuildsGlobal6000Definition.KEventWrites;
        Assert.Equal("AP_MASTER", map["FCP_AP"]);
        Assert.Equal("AP_PANEL_HEADING_HOLD", map["FCP_HDG"]);
        Assert.Equal("AP_NAV1_HOLD", map["FCP_NAV"]);
        Assert.Equal("AP_APR_HOLD", map["FCP_APPR"]);
        Assert.Equal("AP_BC_HOLD", map["FCP_BC"]);
        Assert.Equal("FLIGHT_LEVEL_CHANGE", map["FCP_FLC"]);
        Assert.Equal("AP_ALT_HOLD", map["FCP_ALT"]);
        Assert.Equal("AP_PANEL_VS_HOLD", map["FCP_VS"]);
        Assert.Equal("YAW_DAMPER_TOGGLE", map["FCP_YD"]);
        Assert.Equal("AUTO_THROTTLE_TO_GA", map["FCP_TOGA"]);
        // The stock autothrottle arm does nothing on the Global: never map it.
        Assert.DoesNotContain("AUTO_THROTTLE_ARM", map.Values);
    }

    [Fact]
    public void FcpOrder_MatchesManual()
    {
        // The manual's left-to-right order: speed, heading and lateral, engage, vertical, thrust levers.
        Assert.Equal(new[]
        {
            "Speed Mode", "Speed Units", "Flight Director", "Heading", "Heading Sync",
            "Navigation", "Approach", "Back Course", "Half Bank",
            "Autopilot", "Yaw Damper", "Coupled Side", "Emergency Descent Guard", "Emergency Descent",
            "Altitude Step", "Altitude Units", "Flight Level Change", "Altitude Hold", "VNAV", "Vertical Speed",
            "Autothrottle", "Autothrottle Disconnect", "Go-Around",
        }, IniBuildsGlobal6000Definition.FcpOrder.Select(c => c.Name));
    }

    [Fact]
    public void EveryFcpControl_HasAWriteAndIsNotAGap()
    {
        var def = new IniBuildsGlobal6000Definition();
        foreach (var c in IniBuildsGlobal6000Definition.FcpOrder)
        {
            Assert.True(def.HasFcpWrite(c.Key), $"{c.Name} ({c.Key}) has no write");
            Assert.DoesNotContain(c.Key, IniBuildsGlobal6000Definition.KnownGaps);
            if (c.StateVar != null) Assert.True(def.GetVariables().ContainsKey(c.StateVar), $"{c.Name}: no state var {c.StateVar}");
        }
    }

    [Fact]
    public void Hotkeys_PressTheFcpControls()
    {
        // Through the FCP's own write path, so the autothrottle is its H: event (the stock arm does
        // nothing) and a missing MobiFlight is refused aloud as on the window.
        var map = IniBuildsGlobal6000Definition.HotkeyFcpKeys;
        Assert.Equal("FCP_AP", map[MSFSBlindAssist.Hotkeys.HotkeyAction.ToggleAutopilot1]);
        Assert.Equal("FCP_APPR", map[MSFSBlindAssist.Hotkeys.HotkeyAction.ToggleApproachMode]);
        Assert.Equal("FCP_AT", map[MSFSBlindAssist.Hotkeys.HotkeyAction.ToggleAutothrust]);
        Assert.Equal("1 (>H:INI_PUSH_AT_TOGGLE_1)", IniBuildsGlobal6000Definition.HEventPressRpn("FCP_AT"));
        Assert.All(map.Values, k => Assert.Contains(k, IniBuildsGlobal6000Definition.FcpOrder.Select(c => c.Key)));
    }

    [Fact]
    public void ActiveModes_NamesEngagedModes()
    {
        Assert.Equal("Heading", IniBuildsGlobal6000Definition.ActiveModes(new[] { ("Heading", (double?)1), ("Navigation", 0) }));
        Assert.Equal("Approach, Glideslope", IniBuildsGlobal6000Definition.ActiveModes(new[] { ("Approach", (double?)1), ("Glideslope", 1) }));
        Assert.Equal("None", IniBuildsGlobal6000Definition.ActiveModes(new[] { ("Heading", (double?)0) }));
        Assert.Equal("Not available", IniBuildsGlobal6000Definition.ActiveModes(new[] { ("Heading", (double?)null) }));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TargetText_IsInvariant(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        Assert.Equal("12,500 feet", IniBuildsGlobal6000Definition.TargetText(12500.4, "feet"));
        Assert.Equal("-1,200 feet per minute", IniBuildsGlobal6000Definition.TargetText(-1200, "feet per minute"));
        Assert.Equal("Not available", IniBuildsGlobal6000Definition.TargetText(null, "knots"));
    }
}
