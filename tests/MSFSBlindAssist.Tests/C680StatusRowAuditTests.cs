using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Status rows re-read against Skyward's own logic (C680-FINDINGS/status-rows-audit-2026-12-14.md): each says what its
/// variable means in the vendor code, the right way round, beside the control it belongs to.
/// </summary>
public class C680StatusRowAuditTests
{
    private static readonly IReadOnlyDictionary<string, MSFSBlindAssist.SimConnect.SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    // ---- Passenger oxygen (SOV_Logic.xml Oxygen_Mask_Selector and Masks_Automatic_Deployement)

    [Theory]
    [InlineData(0, 0, 30000, "Off")]                                              // PASS OXY OFF
    [InlineData(1, 0, 8000, "Automatic, flows above a 14,500 foot cabin")]        // NORM, cabin below
    [InlineData(1, 0, 14500, "Automatic, flows above a 14,500 foot cabin")]       // the model's test is strictly above
    [InlineData(1, 0, 14501, "Flowing, cabin above 14,500 feet")]
    [InlineData(0, 1, 0, "Flowing")]                                              // ON forces it at any cabin
    public void PassengerOxygenSaysWhatTheKnobsFlowDoes(double flow, double forced, double cabinFt, string words)
        => Assert.Equal(words, SkywardC680Definition.PassengerOxygenWords(flow, forced, cabinFt));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void PassengerOxygenWordsKeepTheInvariantThousandsSeparator(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("Flowing, cabin above 14,500 feet", SkywardC680Definition.PassengerOxygenWords(1, 0, 20000));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ThePassengerOxygenRowRendersFromTheForceAndTheCabin()
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest("C680_OXY_FLOW_FORCE", 1);
        Assert.True(def.TryGetDisplayOverride("C680_OXY_FLOW", 0, out var shown));
        Assert.Equal("Flowing", shown);
        def.SetLiveForTest("C680_OXY_FLOW_FORCE", 0);
        def.SetLiveForTest("C680_CABIN_ALT", 20000);
        Assert.True(def.TryGetDisplayOverride("C680_OXY_FLOW", 1, out shown));
        Assert.Equal("Flowing, cabin above 14,500 feet", shown);
    }

    // ---- Landing elevation: no simulator variable; the vendor's two avionics settings

    [Theory]
    [InlineData("FMS", "-9999", "From the FMS destination")]
    [InlineData("Manual", "1250", "1,250 feet")]
    [InlineData("Manual", "-9999", "Not set")]
    [InlineData(null, null, "not yet read")]
    [InlineData("Manual", null, "not yet read")]
    public void TheLandingElevationRowSaysWhatTheAvionicsHold(string? mode, string? feet, string words)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal(words, SkywardC680Definition.LandingElevationWords(mode, feet));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheLandingElevationRowReadsNoSimulatorVariable()
    {
        var row = Vars[SkywardC680Definition.LandingElevationKey];
        Assert.Equal(MSFSBlindAssist.SimConnect.SimVarType.LVar, row.Type);
        Assert.Equal(SkywardC680Definition.LandingElevationKey, row.Name);   // derived: the name is the key
        Assert.True(new SkywardC680Definition().TryGetDisplayOverride(SkywardC680Definition.LandingElevationKey, 0, out var shown));
        Assert.Equal("not yet read", shown);                                 // no aircraft attached: nothing read
    }

    [Fact]
    public void ThePassengerOxygenRowIsNamedForThePassengersAndSitsBesidePassOxy()
    {
        Assert.Equal("Passenger Oxygen Flow", Vars["C680_OXY_FLOW"].DisplayName);
        Assert.Equal("Oxy_Flow_Force", Vars["C680_OXY_FLOW_FORCE"].Name);
        Assert.Contains("C680_OXY_FLOW_FORCE", SkywardC680Definition.SilentCachedReadoutKeys);
        var def = new SkywardC680Definition();
        var display = def.GetPanelDisplayVariables();
        var panel = Assert.Single(display, p => p.Value.Contains("C680_OXY_FLOW")).Key;
        Assert.Contains(def.GetPanelControls()[panel], k => k == "C680_PASS_OXY");
        Assert.DoesNotContain("C680_OXY_FLOW", display.Single(p => p.Value.Contains("C680_OXY_L_PSI")).Value);
    }

    // One bottle: the model covers the second gauge (Oxygen_Cover_for_2) and draws only from the left bottle.
    [Fact]
    public void TheRightOxygenGaugeSaysNoSecondBottleWithOneFitted()
    {
        var def = new SkywardC680Definition();
        Assert.False(def.TryGetDisplayOverride("C680_OXY_R_PSI", 1800, out _));   // the option not read yet: the gauge
        def.SetLiveForTest("C680_OXY_TWO", 0);
        Assert.True(def.TryGetDisplayOverride("C680_OXY_R_PSI", 1800, out var shown));
        Assert.Equal("No second bottle", shown);
        def.SetLiveForTest("C680_OXY_TWO", 1);
        Assert.False(def.TryGetDisplayOverride("C680_OXY_R_PSI", 1800, out _));
    }

    // ---- External power: the AVAIL legend is SW_SOV_EXT_GEN_AVAIL while not connected, copied by the switch mirror
    // (on MSFS 2024 the raw flag stayed 1 with the GPU on line, 2026-12-23).

    [Fact]
    public void TheExternalPowerAvailRowIsTheLight()
    {
        var row = Vars["C680_EXT_PWR_AVAIL"];
        Assert.Equal(C680SwitchMirror.ExtAvail, row.Name);
        Assert.Equal("EXT PWR AVAIL Light", row.DisplayName);
        Assert.Equal("Out", row.ValueDescriptions[0]);
        Assert.Equal("Lit", row.ValueDescriptions[1]);
    }
}
