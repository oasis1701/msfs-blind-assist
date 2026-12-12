using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global's panel tree: built from the control inventory in docs/global-6000.md, in the order
/// the manual's Normal Procedures first visit each panel, a guard directly before its switch.
/// </summary>
public sealed class Global6000PanelTests
{
    private static readonly IniBuildsGlobal6000Definition Def = new();

    private static IEnumerable<(string Panel, List<string> Keys)> Panels() =>
        Def.GetPanelControls().Select(kv => (kv.Key, kv.Value));

    [Fact]
    public void EveryPanelControl_IsDefined()
    {
        var vars = Def.GetVariables();
        var missing = Panels().SelectMany(p => p.Keys).Where(k => !vars.ContainsKey(k)).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void EveryPanel_HasControls()
    {
        var controls = Def.GetPanelControls();
        foreach (var panel in Def.GetPanelStructure().SelectMany(s => s.Value))
        {
            Assert.True(controls.TryGetValue(panel, out var keys), $"{panel} has no controls entry");
            Assert.NotEmpty(keys!);
        }
        Assert.Equal(Def.GetPanelStructure().SelectMany(s => s.Value).Count(), controls.Count);
    }

    [Fact]
    public void EachControl_AppearsOnce()
    {
        var dupes = Panels().SelectMany(p => p.Keys).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(dupes);
    }

    [Fact]
    public void DisplayNames_UniquePerPanel()
    {
        var vars = Def.GetVariables();
        foreach (var (panel, keys) in Panels())
        {
            var dupes = keys.GroupBy(k => vars[k].DisplayName).Where(g => g.Count() > 1).Select(g => g.Key);
            Assert.True(!dupes.Any(), $"{panel}: {string.Join(", ", dupes)}");
        }
    }

    [Fact]
    public void Sections_InOrder()
    {
        Assert.Equal(new[] { "Overhead", "Glareshield", "Main Panel", "Pedestal" }, Def.GetPanelStructure().Keys);
    }

    [Fact]
    public void Overhead_PanelOrder_MatchesInventory()
    {
        Assert.Equal(new[]
        {
            "Fire Protection", "Hydraulics", "Electrical", "Exterior Lights", "APU", "Cabin Systems",
            "Aural Warning", "Fuel", "Engine", "Temperature, Bleed and Air Conditioning", "Anti-Ice",
            "Pressurization", "Windshield Heat", "Passenger Signs and Emergency Lights", "Standby Compass",
            "Reading Lights", "Oxygen", "Recorders",
        }, Def.GetPanelStructure()["Overhead"]);
    }

    [Fact]
    public void OtherSections_PanelOrder_FollowFirstFlowVisit()
    {
        var s = Def.GetPanelStructure();
        Assert.Equal(new[] { "Captain's Tuning Panel", "Flight Control Panel", "First Officer's Tuning Panel" }, s["Glareshield"]);
        Assert.Equal(new[] { "Pilot Side Panels", "HUD", "Standby Instrument", "TAWS", "Landing Gear", "Yokes" }, s["Main Panel"]);
        Assert.Equal(new[]
        {
            "Engine Run", "Flight Spoiler", "RAT and Gear Release", "Cockpit Lights", "Parking Brake",
            "Reversion Switch Panel", "Ground Lift Dump", "Trims", "Thrust Levers", "Crew Area",
        }, s["Pedestal"]);
    }

    [Theory]
    [InlineData("GUARD_L_HYD_SOV", "SWITCH_L_HYD_SOV")]
    [InlineData("GUARD_R_HYD_SOV", "SWITCH_R_HYD_SOV")]
    [InlineData("GUARD_EMER_DC", "SWITCH_EMER_DC")]
    [InlineData("GUARD_RAT", "SWITCH_RAT")]
    [InlineData("GUARD_AURAL_WRN_1", "SWITCH_AURAL_WRN_1")]
    [InlineData("GUARD_AURAL_WRN_2", "SWITCH_AURAL_WRN_2")]
    [InlineData("GUARD_AIR_RAM", "SWITCH_AIR_RAM")]
    [InlineData("GUARD_AUX_PRESS", "SWITCH_AUX_PRESS")]
    [InlineData("SWITCH_EMER_DEPRESS_GUARD", "SWITCH_DITCHING")]
    [InlineData("BUTTON_FCP_EDM_GUARD", "BUTTON_FCP_EDM")]
    [InlineData("GEAR_MANUAL_RELEASE_COVER", "RAT_MAN_DEPLOY")]
    public void Guard_PrecedesItsSwitch(string guard, string covered)
    {
        var keys = Panels().Single(p => p.Keys.Contains(guard)).Keys;
        Assert.Equal(covered, keys[keys.IndexOf(guard) + 1]);
    }

    [Fact]
    public void EveryGuard_IsPaired()
    {
        // Every guard in the tree is one Guard_PrecedesItsSwitch checks (the HUD cover is not a guard).
        var guards = Panels().SelectMany(p => p.Keys)
            .Where(k => k.Contains("GUARD") || k == "GEAR_MANUAL_RELEASE_COVER").ToHashSet();
        Assert.Equal(new HashSet<string>
        {
            "GUARD_L_HYD_SOV", "GUARD_R_HYD_SOV", "GUARD_EMER_DC", "GUARD_RAT", "GUARD_AURAL_WRN_1",
            "GUARD_AURAL_WRN_2", "GUARD_AIR_RAM", "GUARD_AUX_PRESS", "SWITCH_EMER_DEPRESS_GUARD",
            "BUTTON_FCP_EDM_GUARD", "GEAR_MANUAL_RELEASE_COVER",
        }, guards);
    }

    [Fact]
    public void KnownGaps_AreNotInTree_AndAreListedInTheDoc()
    {
        var tree = Panels().SelectMany(p => p.Keys).ToHashSet();
        string doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "global-6000.md"));
        int start = doc.IndexOf("## Known gaps", StringComparison.Ordinal);
        int end = doc.IndexOf("## ", start + 3, StringComparison.Ordinal);
        string gaps = doc[start..end];

        Assert.NotEmpty(IniBuildsGlobal6000Definition.KnownGaps);
        foreach (var gap in IniBuildsGlobal6000Definition.KnownGaps)
        {
            Assert.DoesNotContain(gap, tree);
            Assert.Contains(gap, gaps);
        }
    }

    [Fact]
    public void ContinuousNames_AreUnique()
    {
        var dupes = Def.GetVariables().Values
            .Where(v => v.UpdateFrequency == UpdateFrequency.Continuous && !v.ExcludeFromBatch)
            .GroupBy(v => v.Name).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(dupes);
    }

    [Fact]
    public void Combos_HaveTwoOrMoreValues()
    {
        var vars = Def.GetVariables();
        foreach (var key in Panels().SelectMany(p => p.Keys))
        {
            var v = vars[key];
            if (v.RenderAsButton) continue;
            Assert.True(v.ValueDescriptions.Count >= 2, $"{key} has {v.ValueDescriptions.Count} values");
        }
    }

    [Fact]
    public void Switches_AreWatched_ButtonsAreNot()
    {
        var vars = Def.GetVariables();
        foreach (var key in Panels().SelectMany(p => p.Keys))
        {
            var v = vars[key];
            if (v.RenderAsButton)
                Assert.Equal(UpdateFrequency.Never, v.UpdateFrequency);
            else
                Assert.True(v.UpdateFrequency == UpdateFrequency.Continuous && v.IsAnnounced, $"{key} is not watched");
        }
    }

    [Fact]
    public void NeverInTree_ApuSpringRelease_AndUnmeasuredWrites()
    {
        var tree = Panels().SelectMany(p => p.Keys).ToHashSet();
        // CPL is the autopilot window's (H:INI_PUSH_CPL); the oil panel is a listed gap.
        Assert.DoesNotContain("BUTTON_FCP_cpl", tree);
        Assert.DoesNotContain("SWITCH_OIL_SYSTEM", tree);
        Assert.Contains("KNOB_APU", tree);
    }

    [Theory]
    [InlineData("LIGHT NAV", "NAV_LIGHTS_SET")]
    [InlineData("LIGHT LOGO", "LOGO_LIGHTS_SET")]
    [InlineData("LIGHT STROBE", "STROBES_SET")]
    public void ExteriorLights_WithoutAnLVar_UseTheStockSetEvent(string simvar, string evt)
    {
        var (key, v) = Def.GetVariables().Single(kv => kv.Value.Name == simvar && kv.Value.Type == SimVarType.SimVar
            && Def.GetPanelControls()["Exterior Lights"].Contains(kv.Key));
        Assert.Equal(evt, IniBuildsGlobal6000Definition.KEventWrites[key]);
        Assert.Equal("1 (>K:" + evt + ")", IniBuildsGlobal6000Definition.KEventRpn(key, 1));
        Assert.Equal("Off", v.ValueDescriptions[0]);
    }

    [Theory]
    [InlineData("MASTER_DISCO_003", "INI_PUSH_MSTR_DISC_1")]
    [InlineData("MASTER_DISCO_2", "INI_PUSH_MSTR_DISC_2")]
    [InlineData("AT_DISCO_ENG_1", "INI_PUSH_AT_DISC_1")]
    [InlineData("AT_DISCO_ENG_2", "INI_PUSH_AT_DISC_2")]
    [InlineData("BUTTON_FCP_EDM", "BUTTON_FCP_EDM")]
    public void HPressButtons_FireTheirMeasuredHEvent(string key, string hEvent)
    {
        Assert.Equal("1 (>H:" + hEvent + ")", IniBuildsGlobal6000Definition.HEventPressRpn(key));
        Assert.True(Def.GetVariables()[key].RenderAsButton);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TemperatureKnob_Labels_AreInvariant(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var labels = new IniBuildsGlobal6000Definition().GetVariables()["KNOB_COCKPIT_TEMP"].ValueDescriptions;
            Assert.Equal("15 degrees", labels[0]);
            Assert.Equal("25 degrees", labels[50]);
            Assert.Equal("35 degrees", labels[100]);
            Assert.Equal(11, labels.Count);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
