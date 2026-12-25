using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Structural checks for the Skyward Citation Sovereign+ panel tree. The load-bearing one is
/// <see cref="EveryPanelHasAControlsEntry"/>: a panel named in GetPanelStructure() but absent
/// from BuildPanelControls() renders COMPLETELY BLANK with no error anywhere.
/// </summary>
public class C680PanelStructureTests
{
    private static SkywardC680Definition Def() => new();

    [Fact]
    public void EveryPanelHasAControlsEntry()
    {
        var def = Def();
        var controls = def.GetPanelControls();
        var missing = def.GetPanelStructure().SelectMany(s => s.Value).Where(p => !controls.ContainsKey(p)).ToList();
        Assert.True(missing.Count == 0, "These panels would render blank: " + string.Join(", ", missing));
    }

    [Fact]
    public void PanelNamesAreUniqueAcrossSections()
    {
        var all = Def().GetPanelStructure().SelectMany(s => s.Value).ToList();
        var dupes = all.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(dupes.Count == 0, "Duplicate panel names: " + string.Join(", ", dupes));
    }

    [Fact]
    public void SectionsFollowTheCockpit()
    {
        var expected = new[] { "Overhead", "Glareshield", "Instrument Panel", "Tilt Panels", "Pedestal",
            "Circuit Breakers", "Cabin and Options" };
        Assert.Equal(expected, Def().GetPanelStructure().Keys.ToArray());
    }

    /// <summary>The yoke after the standby instrument, oxygen right after pressurization, and the cockpit's movable
    /// items, the cabin, then the options, then the seat in the last section.</summary>
    [Fact]
    public void MovedPanelsSitInTheirOrder()
    {
        var s = Def().GetPanelStructure();
        Assert.Equal(new[] { "Standby Instrument", "Yoke" }, s["Instrument Panel"]);
        Assert.Equal(new[] { "Electrical", "Audio and Dimming", "Landing Gear", "Anti-Ice" }, s["Tilt Panels"]);
        var pedestal = s["Pedestal"];
        Assert.Equal(pedestal.IndexOf("Pressurization and Bleed") + 1, pedestal.IndexOf("Oxygen"));
        Assert.Equal(new[] { "Cockpit Furniture", "Cabin Lights and Music", "Aircraft Options", "Crew Seat" }, s["Cabin and Options"]);
    }

    /// <summary>Where a control sits in the cockpit (C680-FINDINGS/panel-layout-2026-12-14.md, approved 2026-12-14).</summary>
    [Theory]
    [InlineData("C680_LDG_L", "Overhead", "Exterior Lights")]
    [InlineData("C680_KNOB_PANEL", "Overhead", "Cockpit Lighting")]
    [InlineData("C680_KNOB_CKPT_R", "Overhead", "Cockpit Lighting")]
    [InlineData("C680_EMER_LTS", "Overhead", "Emergency Lights and Passenger Signs")]
    [InlineData("C680_SEAT_BELTS", "Overhead", "Emergency Lights and Passenger Signs")]
    [InlineData("C680_AP_MASTER", "Glareshield", "Autopilot and Flight Director")]
    [InlineData("C680_FIRE_L", "Glareshield", "Engine Fire")]
    [InlineData("C680_MASTER_WARN_ACK", "Glareshield", "Master Warning and Caution")]
    [InlineData("C680_SAI_BARO_SET", "Instrument Panel", "Standby Instrument")]
    [InlineData("C680_CABIN_INTERNET", "Instrument Panel", "Standby Instrument")]
    [InlineData("C680_BATT_L", "Tilt Panels", "Electrical")]
    [InlineData("C680_PASS_OXY", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_COM1_121", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_KNOB_MFD", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_KNOB_GTC_MFD", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_GEAR", "Tilt Panels", "Landing Gear")]
    [InlineData("C680_EMER_BRAKE", "Tilt Panels", "Landing Gear")]
    [InlineData("C680_GRAV_GEAR_MAIN", "Tilt Panels", "Landing Gear")]
    [InlineData("C680_GRAV_GEAR_NOSE", "Tilt Panels", "Landing Gear")]
    [InlineData("C680_PITOT_L", "Tilt Panels", "Anti-Ice")]
    [InlineData("C680_ELT", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_KNOB_PFD_R", "Tilt Panels", "Audio and Dimming")]
    [InlineData("C680_BOOST_L", "Pedestal", "Fuel")]
    [InlineData("C680_TRIM_NU", "Pedestal", "Pitch Trim and Rudder Bias")]
    [InlineData("C680_RUDDER_BIAS", "Pedestal", "Pitch Trim and Rudder Bias")]
    [InlineData("C680_AT_ARM", "Pedestal", "Thrust and Autothrottle")]
    [InlineData("C680_TOGA", "Pedestal", "Thrust and Autothrottle")]
    [InlineData("C680_FLAPS", "Pedestal", "Flaps and Speedbrake")]
    [InlineData("C680_HYD_AUX", "Pedestal", "Hydraulics")]
    [InlineData("C680_STARTER_L", "Pedestal", "Engine Start")]
    [InlineData("C680_APU_KNOB", "Pedestal", "APU")]
    [InlineData("C680_FIRE_APU", "Pedestal", "APU and Baggage Fire")]
    [InlineData("C680_BAG_HEAT", "Pedestal", "APU and Baggage Fire")]
    [InlineData("C680_PRESS_SRC", "Pedestal", "Pressurization and Bleed")]
    [InlineData("C680_CVR_TEST", "Pedestal", "Cockpit Voice Recorder")]
    [InlineData("C680_PARK_BRAKE", "Pedestal", "Control Lock and Trim")]
    [InlineData("C680_TRIM_AIL_L", "Pedestal", "Control Lock and Trim")]
    [InlineData("C680_AP_DISC", "Instrument Panel", "Yoke")]
    [InlineData("C680_CWS", "Instrument Panel", "Yoke")]
    [InlineData("C680_IDENT", "Instrument Panel", "Yoke")]
    [InlineData("C680_OXY_TEST_L", "Pedestal", "Oxygen")]
    [InlineData("C680_MASK_L", "Pedestal", "Oxygen")]
    [InlineData("C680_WINDOW_L", "Cabin and Options", "Cockpit Furniture")]
    [InlineData("C680_CURTAIN", "Cabin and Options", "Cockpit Furniture")]
    [InlineData("C680_CABIN_OVERHEAD","Cabin and Options", "Cabin Lights and Music")]
    [InlineData("C680_LIGHT_ENTRY", "Cabin and Options", "Cabin Lights and Music")]
    [InlineData("C680_LIGHT_VANITY", "Cabin and Options", "Cabin Lights and Music")]
    [InlineData("C680_SEAT", "Cabin and Options", "Crew Seat")]
    [InlineData("C680_AT_LOCK", "Cabin and Options", "Aircraft Options")]
    [InlineData("C680_TILLER", "Cabin and Options", "Aircraft Options")]
    [InlineData("C680_OXY_TWO", "Cabin and Options", "Aircraft Options")]
    public void EachControlSitsWhereTheCockpitHasIt(string key, string section, string panel)
    {
        var def = Def();
        string shown = C680Pushes.PanelKey(key);   // a latching push's row sits on the panel as its push button
        var holding = def.GetPanelControls().Where(p => p.Value.Contains(shown)).Select(p => p.Key).ToList();
        Assert.Equal(new[] { panel }, holding);
        Assert.Contains(panel, def.GetPanelStructure()[section]);
    }

    /// <summary>The pitch trim rows are on the pedestal only, never repeated on the Yoke panel.</summary>
    [Fact]
    public void NoControlIsOnTwoPanels()
    {
        var dupes = Def().GetPanelControls().SelectMany(p => p.Value.Select(k => (Key: k, Panel: p.Key)))
            .GroupBy(x => x.Key).Where(g => g.Count() > 1).Select(g => g.Key + ": " + string.Join(", ", g.Select(x => x.Panel))).ToList();
        Assert.True(dupes.Count == 0, "On two panels: " + string.Join("; ", dupes));
    }

    /// <summary>The breaker panels: the left sidewall's buses first, then the right's.</summary>
    [Fact]
    public void BreakerPanelsAreTheLeftWallThenTheRight()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2024");
        var titles = def.GetPanelStructure()["Circuit Breakers"];
        int firstRight = titles.FindIndex(t => t.StartsWith("Right ", StringComparison.Ordinal));
        Assert.True(firstRight > 0);
        Assert.All(titles.Skip(firstRight), t => Assert.StartsWith("Right ", t));
    }

    [Fact]
    public void IdentityIsReported()
    {
        Assert.Equal("SKYWARD_C680", Def().AircraftCode);
        Assert.Equal("Skyward Citation Sovereign+", Def().AircraftName);
    }

    /// <summary>
    /// A panel is EITHER built OR on this list, never silently empty. Building a panel takes it
    /// off the list; the mirror assertion fails when a built panel is still listed, so the list
    /// cannot go stale in either direction.
    /// </summary>
    public static readonly string[] NotBuiltYet = Array.Empty<string>();

    [Fact]
    public void EveryPanelIsBuiltOrKnownUnbuilt()
    {
        var def = Def();
        var controls = def.GetPanelControls();
        var display = def.GetPanelDisplayVariables();
        foreach (var panel in def.GetPanelStructure().SelectMany(s => s.Value))
        {
            bool built = (controls.TryGetValue(panel, out var c) && c.Count > 0) || (display.TryGetValue(panel, out var d) && d.Count > 0);
            bool listed = NotBuiltYet.Contains(panel);
            Assert.True(built != listed, built ? $"'{panel}' is built but still listed in NotBuiltYet" : $"'{panel}' is empty and not listed in NotBuiltYet");
        }
    }

    [Fact]
    public void SeatMapsToTheRightUnits()
    {
        Assert.Equal(1, C680Seat.GtcIndexFor(C680Seat.Side.Pilot, isMfd: false));
        Assert.Equal(4, C680Seat.GtcIndexFor(C680Seat.Side.Copilot, isMfd: false));
        Assert.Equal(2, C680Seat.GtcIndexFor(C680Seat.Side.Pilot, isMfd: true));
        Assert.Equal(3, C680Seat.GtcIndexFor(C680Seat.Side.Copilot, isMfd: true));
        Assert.Equal(2, C680Seat.PfdIndex(C680Seat.Side.Copilot));
        Assert.Equal(C680Seat.Side.Copilot, C680Seat.Other(C680Seat.Side.Pilot));
    }
}
