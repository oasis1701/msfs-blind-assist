using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The cockpit lights each curated panel shows, matched to their rows from the generated map.</summary>
public class A350PanelLampsTests
{
    private static readonly A350ControlMap Map = A350ControlMap.Load();
    private static readonly IReadOnlyList<A350Lamp> Lamps =
        A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Overhead" });

    private static A350Lamp Lamp(string node) => Assert.Single(Lamps, l => l.Node == node);

    // Tools review 2026-10-30: finding each lamp's control made two strings for every lamp and control pair, about 35 MB
    // for each definition built (MSFSBA's on every A350 load, and nearly every A350 test's).
    [Fact]
    public void Resolving_every_sections_lamps_allocates_little()
    {
        var placement = A350PanelLayout.Place(Map);
        A350PanelLamps.Resolve(Map, placement, A350PanelLayout.SectionOrder);   // warm: the JIT, the regexes
        long before = GC.GetAllocatedBytesForCurrentThread();
        var lamps = A350PanelLamps.Resolve(Map, placement, A350PanelLayout.SectionOrder);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.NotEmpty(lamps);
        Assert.True(allocated < 8_000_000, $"resolving the lamps allocated {allocated:N0} bytes");
    }

    [Fact]
    public void A_fault_legend_is_shown_on_its_rows_panel_named_after_the_row()
    {
        var fault = Lamp("ELEC_BAT_1_SEQ1_LIGHT");
        Assert.Equal("ELEC", fault.Panel);
        Assert.Equal("BAT 1 fault light", fault.Name);
        Assert.Equal("A350_LT_ELEC_BAT_1_SEQ1_LIGHT", fault.Key);
    }

    [Fact]
    public void A_legend_that_only_mirrors_its_own_switch_is_left_out()
    {
        Assert.DoesNotContain(Lamps, l => l.Node == "ELEC_BAT_1_SEQ2_LIGHT");      // OFF: (BAT 1 switch) 0 ==
        Assert.DoesNotContain(Lamps, l => l.Node == "ANTI_ICE_WING_SEQ2_LIGHT");   // ON
    }

    [Fact]
    public void A_legend_that_reads_more_than_its_switch_is_kept()
    {
        Assert.Contains(Lamps, l => l.Node == "IRS_ADR_1_SEQ2_LIGHT");   // OFF only while its IRS runs
        Assert.Contains(Lamps, l => l.Node == "CARGO_AIR_COND_AFT_ISOL_VALVE_SEQ1_LIGHT");   // button and valve disagree
    }

    [Fact]
    public void A_button_with_no_position_shows_every_legend()
    {
        Assert.Equal("APU start available light", Lamp("APU_START_SEQ1_LIGHT").Name);
        Assert.Contains(Lamps, l => l.Node == "APU_START_SEQ2_LIGHT");
    }

    [Fact]
    public void Lamps_of_sections_not_curated_are_not_shown()
    {
        Assert.DoesNotContain(Lamps, l => l.Node.StartsWith("EFIS_", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_legends_of_one_button_lit_by_one_rule_are_one_light()
    {
        var glareshield = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Glareshield" });
        Assert.Single(glareshield, l => l.Node.StartsWith("FCU_ATC_MSG_LEFT_", StringComparison.Ordinal));
        Assert.Single(glareshield, l => l.Node.StartsWith("FCU_AUTO_LAND_LEFT_", StringComparison.Ordinal));
    }

    [Fact]
    public void The_master_warning_is_read_from_its_steady_state_not_its_flashing_legends()
    {
        // Live 2026-10-28: MASTER WARN flashes (0.5 s lit, 0.5 s dark) and the 1 Hz delivery caught only its dark phase
        // for a whole fire test, twice in three; INI_MASTER_WARNING_ACTIVE holds 1 for the whole warning, until the
        // pilot's press. One light per button, as both its legends now read the same state.
        var glareshield = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Glareshield" });
        var warnings = glareshield.Where(l => l.Node.StartsWith("FCU_MASTER_WARNING_", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "FCU_MASTER_WARNING_LEFT_SEQ1_LIGHT", "FCU_MASTER_WARNING_RIGHT_SEQ1_LIGHT" }, warnings.Select(l => l.Node));
        Assert.All(warnings, l => Assert.Contains("INI_MASTER_WARNING_ACTIVE", l.Rule.Inputs));
        var captain = warnings[0].Rule;
        Assert.True(captain.IsLit(v => v == "INI_MASTER_WARNING_ACTIVE" ? 1 : 0));   // a warning, in a dark phase
    }

    // Live 2026-10-30, the AP disconnected on the runway (AUTO FLT AP OFF, red): MASTER WARN flashed (about 0.52 s lit, 0.52 s
    // dark) with INI_MASTER_WARNING_ACTIVE at 0; INI_AUTOPILOT_DISCONNECT_LIGHT held 1 until the pilot's MASTER WARN press put
    // both out. The 1 Hz delivery caught runs of dark phases and "Master warning on" was said four times in 21 s.
    [Fact]
    public void The_master_warning_holds_through_an_autopilot_disconnect_warning()
    {
        var glareshield = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Glareshield" });
        var warnings = glareshield.Where(l => l.Node.StartsWith("FCU_MASTER_WARNING_", StringComparison.Ordinal)).ToList();
        Assert.All(warnings, l => Assert.Contains("INI_AUTOPILOT_DISCONNECT_LIGHT", l.Rule.Inputs));
        Assert.True(warnings[0].Rule.IsLit(v => v == "INI_AUTOPILOT_DISCONNECT_LIGHT" ? 1 : 0));   // a dark phase
        Assert.False(warnings[0].Rule.IsLit(_ => 0));
    }

    [Theory]
    [InlineData("INI_MASTER_WARNING_CAPT_TOP")]
    [InlineData("INI_MASTER_WARNING_CAPT_BOTTOM")]
    public void The_master_warning_still_reads_its_own_legends(string legend)
    {
        // Review 2026-10-28: the steady state replaced the legends' own rule, so anything that lights a legend without a
        // warning (the annunciator test, another path) read Off and was never said. The steady state now adds to them.
        var glareshield = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Glareshield" });
        var captain = glareshield.Single(l => l.Node == "FCU_MASTER_WARNING_LEFT_SEQ1_LIGHT").Rule;
        Assert.True(captain.IsLit(v => v == legend ? 1 : 0));
        Assert.False(captain.IsLit(_ => 0));
    }

    [Fact]
    public void A_selectors_position_markers_are_left_out()
    {
        // Each ND mode and range position has a marker light; the selector row already says the position.
        var glareshield = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Glareshield" });
        Assert.DoesNotContain(glareshield, l => l.Node.StartsWith("EFIS_MODE_", StringComparison.Ordinal));
        Assert.DoesNotContain(glareshield, l => l.Node.StartsWith("EFIS_RANGE_", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_oxygen_masks_flow_blinker_is_shown_with_no_bus()
    {
        // Live 2026-10-28: holding a mask's PRESS TO TEST turns its flow blinker yellow (INI_OXYTEST_BLINKER_CPT 1, the
        // oxy_test sound), 0 once released. A mechanical indicator with no lamp node and no bus.
        var cockpit = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Cockpit" });
        // Each beside its own mask: the pilots' on their side's panel (owner 2026-10-27), the observers' on the shared one.
        Assert.Equal(new Dictionary<string, string>
        {
            ["Captain oxygen flow blinker"] = "Captain Oxygen Mask",
            ["First officer oxygen flow blinker"] = "First Officer Oxygen Mask",
            ["Third occupant oxygen flow blinker"] = "Observer Oxygen Masks",
            ["Fourth occupant oxygen flow blinker"] = "Observer Oxygen Masks",
        }, cockpit.Where(l => l.Node.StartsWith("OXYTEST_BLINKER_", StringComparison.Ordinal)).ToDictionary(l => l.Name, l => l.Panel));
        // 1.2.8 renamed the blinkers' variables (INI_OXY_BLINKER_<seat>, the observers' 1 and 2); the lights keep their keys.
        Assert.Equal(new[] { "INI_OXY_BLINKER_CPT", "INI_OXY_BLINKER_FO", "INI_OXY_BLINKER_1", "INI_OXY_BLINKER_2" },
            new[] { "CPT", "FO", "TO", "4TH" }.Select(seat => cockpit.Single(l => l.Node == "OXYTEST_BLINKER_" + seat).Rule.Inputs.Single()));
        var captain = cockpit.Single(l => l.Node == "OXYTEST_BLINKER_CPT");
        Assert.Equal("A350_LT_OXYTEST_BLINKER_CPT", captain.Key);
        Assert.Equal(A350LightPower.None, captain.Power);
        Assert.True(captain.IsLit(key => key == captain.Key ? 1 : null));
        Assert.False(captain.IsLit(key => key == captain.Key ? 0 : null));
    }

    /// <summary>[A350-44] (the owner, 2026-12-21; from 2026-10-27 until then no panel showed both pilots' lights): a panel both
    /// pilots work shows both pilots' lights. Each key's light is named for its key's pilot, the captain's keys' lights before
    /// the first officer's as their rows stand; the lights no key owns follow, a pilot at a time. One pilot's own panel (a
    /// side panel, an RMP, a mask) still shows that pilot's lights alone.</summary>
    [Fact]
    public void A_both_pilot_panel_shows_both_pilots_lights_each_named_for_its_pilot()
    {
        var placement = A350PanelLayout.Place(Map);
        static int Side(string name) => A350PanelLayout.SideRank(name);
        var both = A350PanelLamps.Resolve(Map, placement, placement.Structure.Keys).GroupBy(l => l.Panel)
            .Where(g => g.Any(l => Side(l.Name) == 1) && g.Any(l => Side(l.Name) == 2)).ToList();
        Assert.Equal(new[] { "Display Transfer", "ECAM Control Panel", "Warnings" }, both.Select(g => g.Key).OrderBy(p => p, StringComparer.Ordinal));
        foreach (var panel in both)
        {
            var rows = placement.RowsByPanel[panel.Key];
            Assert.Contains(rows, r => Side(r.Name) == 1);
            Assert.Contains(rows, r => Side(r.Name) == 2);
            var keyLights = panel.Where(l => l.ControlId != null).ToList();
            Assert.All(keyLights, l => Assert.Equal(Side(rows.First(r => r.Control?.Id == l.ControlId).Name), Side(l.Name)));
            Assert.Equal(keyLights.Select(l => Side(l.Name)).OrderBy(s => s), keyLights.Select(l => Side(l.Name)));
            var indicators = panel.Where(l => l.ControlId == null).Select(l => Side(l.Name)).ToList();
            Assert.Equal(indicators.OrderBy(s => s), indicators);
        }
    }

    [Theory]
    // Lamps the map has but no placed control owns (found 2026-10-28 by scanning every emissive material's variables
    // against what MSFSBA reads): each is shown on the panel a pilot finds it on. Every one of them (review, 2026-10-28).
    // The bottles on the one smoke panel and both pilots' priority lights on the one "Warnings" panel ([A350-44], 2026-12-21).
    [InlineData("Overhead", "CARGO_SMOKE_BOTTLE_1_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 1 discharged light")]
    [InlineData("Overhead", "CARGO_SMOKE_BOTTLE_2_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 2 discharged light")]
    [InlineData("Overhead", "CARGO_SMOKE_BOTTLE_3_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 3 discharged light")]
    [InlineData("Overhead", "VENT_AVNCS_SMOKE_SEQ1_LIGHT", "Ventilation", "Avionics smoke light")]
    [InlineData("Overhead", "MLG_BAY_LIGHT_SEQ1_LIGHT", "Fire", "MLG bay fire light")]
    [InlineData("Overhead", "IRS_ON_BAT_LIGHT", "ADIRS", "IRS on battery light")]
    [InlineData("Overhead", "CABIN_LAVATORY_SEQ1_LIGHT", "Cabin", "Lavatory occupied light")]
    [InlineData("Glareshield", "FCU_SIDESTICK_PRIORITY_LEFT_SEQ1_LIGHT", "Warnings", "Captain priority light")]
    [InlineData("Glareshield", "FCU_SIDESTICK_PRIORITY_LEFT_SEQ2_LIGHT", "Warnings", "Captain priority arrow light")]
    [InlineData("Glareshield", "FCU_SIDESTICK_PRIORITY_RIGHT_SEQ1_LIGHT", "Warnings", "First officer priority light")]
    [InlineData("Glareshield", "FCU_SIDESTICK_PRIORITY_RIGHT_SEQ2_LIGHT", "Warnings", "First officer priority arrow light")]
    // The pedestal door panel's OPEN and FAULT: its switch has no row ([A350-45], 2026-12-21), so no control owns them, and
    // they stand beside the door's own rows in the Cockpit section.
    [InlineData("Cockpit", "CKPT_DOOR_LT_SEQ1_LIGHT", "Doors and Hatches", "Cockpit door open light")]
    [InlineData("Cockpit", "CKPT_DOOR_LT_SEQ2_LIGHT", "Doors and Hatches", "Cockpit door fault light")]
    [InlineData("Instrument", "LDG_ARROW_SEQ1_LIGHT", "Gear", "Gear lever red arrow light")]
    // Live 2026-10-28: RMP 1's BRT/OFF knob at 0 lit RMP_1_OFF_LIGHT_SEQ1; the lower legend's meaning is not known yet.
    [InlineData("Pedestal", "RMP_1_OFF_LIGHT_SEQ1_LIGHT", "Captain RMP", "Captain RMP off light")]
    [InlineData("Pedestal", "RMP_1_OFF_LIGHT_SEQ2_LIGHT", "Captain RMP", "Captain RMP off lower legend light")]
    [InlineData("Pedestal", "RMP_2_OFF_LIGHT_SEQ1_LIGHT", "First Officer RMP", "First officer RMP off light")]
    [InlineData("Pedestal", "RMP_2_OFF_LIGHT_SEQ2_LIGHT", "First Officer RMP", "First officer RMP off lower legend light")]
    [InlineData("Pedestal", "RMP_3_OFF_LIGHT_SEQ1_LIGHT", "RMP 3", "RMP 3 off light")]
    [InlineData("Pedestal", "RMP_3_OFF_LIGHT_SEQ2_LIGHT", "RMP 3", "RMP 3 off lower legend light")]
    public void A_lamp_no_control_owns_is_shown_where_the_pilot_sees_it(string section, string node, string panel, string name)
    {
        var lamps = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { section });
        var lamp = Assert.Single(lamps, l => l.Node == node);
        Assert.Equal(panel, lamp.Panel);
        Assert.Equal(name, lamp.Name);
    }

    [Fact]
    public void A_lamp_knows_the_control_it_lights() =>
        Assert.Equal("AIRLINER_ELEC_BAT_1", Lamp("ELEC_BAT_1_SEQ1_LIGHT").ControlId);

    [Fact]
    public void No_two_lamps_on_a_panel_share_a_name()
    {
        foreach (var panel in Lamps.GroupBy(l => l.Panel))
            Assert.Equal(panel.Count(), panel.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void No_lamp_shares_a_name_with_a_row_on_its_panel()
    {
        var placement = A350PanelLayout.Place(Map);
        foreach (var lamp in Lamps)
            Assert.DoesNotContain(placement.RowsByPanel[lamp.Panel], r => string.Equals(r.Name, lamp.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_lamp_is_lit_only_while_its_rule_holds_and_its_bus_lights_it()
    {
        var fault = Lamp("ELEC_BAT_1_SEQ1_LIGHT");   // DC
        Func<string, double?> read(double state, double? power) => key =>
            key == A350PanelLamps.DcPowerKey ? power : key == fault.Key ? state : null;
        Assert.True(fault.IsLit(read(1, 1)));
        Assert.False(fault.IsLit(read(1, 0)));
        Assert.False(fault.IsLit(read(0, 1)));
        Assert.Null(fault.IsLit(read(1, null)));
    }

    [Fact]
    public void Each_input_arrives_under_one_key_the_first_under_the_lamps_own()
    {
        var off = Lamp("IRS_ADR_1_SEQ2_LIGHT");   // (L:INI_ADR1_BUTTON) ! (L:INI_IRS1_STATE) 0 > and
        Assert.Equal(off.Key, off.KeyFor("INI_ADR1_BUTTON"));
        Assert.Equal("A350_IN_INI_IRS1_STATE", off.KeyFor("INI_IRS1_STATE"));
        Assert.Equal(new[] { off.Key, "A350_IN_INI_IRS1_STATE", A350PanelLamps.AcPowerKey, A350PanelLamps.AnnLtKey }, off.InputKeys);
    }

    // ANN LT TEST lights every annunciator: the cockpit's rule is (state OR test) x its bus's light power (tools/a350-gen
    // lamp_rule); the map keeps the state alone, so every light read off through the test. The oxygen flow blinkers are
    // mechanical: no test.
    [Fact]
    public void The_annunciator_test_lights_every_lamp_on_a_powered_bus()
    {
        var fault = Lamp("ELEC_BAT_1_SEQ1_LIGHT");   // DC
        Func<string, double?> read(double annLt, double power) => key =>
            key == A350PanelLamps.AnnLtKey ? annLt : key == A350PanelLamps.DcPowerKey ? power : key == fault.Key ? 0 : null;
        Assert.False(fault.IsLit(read(1, 1)));   // BRT, no fault
        Assert.True(fault.IsLit(read(0, 1)));    // TEST
        Assert.False(fault.IsLit(read(0, 0)));   // TEST, its bus dark
        Assert.All(Lamps, l => Assert.Contains(A350PanelLamps.AnnLtKey, l.InputKeys));
        var blinker = A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), new[] { "Cockpit" })
            .First(l => l.Node.StartsWith("OXYTEST_BLINKER_", StringComparison.Ordinal));
        Assert.DoesNotContain(A350PanelLamps.AnnLtKey, blinker.InputKeys);
        Assert.False(blinker.IsLit(key => key == A350PanelLamps.AnnLtKey ? 0 : key == blinker.Key ? 0 : null));
    }

    // ---- 2.0.0 lamp rules, read live against the cockpit (2026-12-18) ----

    private static readonly IReadOnlyList<A350Lamp> Offered =
        A350PanelLamps.Resolve(Map, A350PanelLayout.Place(Map), IniBuildsA350Definition.CuratedSections);

    /// <summary>Every variable a lamp the app offers reads, by the key it arrives under, is registered by the definition under
    /// that name, with the bus's light power and the annunciator test the lamp is made of: a rule naming a variable the
    /// definition does not stream would read as no light for ever.</summary>
    [Fact]
    public void Every_lamp_rule_reads_only_registered_variables()
    {
        var vars = new IniBuildsA350Definition().GetVariables();
        var missing = new List<string>();
        foreach (var lamp in Offered)
        {
            foreach (var input in lamp.Rule.Inputs)
                if (!vars.TryGetValue(lamp.KeyFor(input), out var def) || def.Name != input)
                    missing.Add($"{lamp.Node}: {input}");
            foreach (var key in lamp.InputKeys)
                if (!vars.ContainsKey(key))
                    missing.Add($"{lamp.Node}: key {key}");
        }
        Assert.True(missing.Count == 0, "read by a lamp rule, not registered: " + string.Join("; ", missing));
    }

    /// <summary>No lamp rule of the map, offered or not, reads a variable 2.0.0 no longer has.</summary>
    [Fact]
    public void No_lamp_rule_of_the_map_reads_a_variable_gone_in_2_0_0()
    {
        var gone = A350VanishedVariablesTests.Gone().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reading = Map.Lamps.SelectMany(l => A350LampRule.Parse(l.State).Inputs.Select(i => (l.Node, Input: i)))
            .Where(p => gone.Contains(p.Input)).Select(p => $"{p.Node}: {p.Input}").ToList();
        Assert.True(reading.Count == 0, "a lamp rule reads a variable gone in 2.0.0: " + string.Join("; ", reading));
    }

    private static string[] Inputs(A350MapLamp lamp) => A350LampRule.Parse(lamp.State).Inputs.ToArray();

    /// <summary>The map lamps the app does not offer (154 at 2.0.0, the 6 display power keys' backlights besides), each group with
    /// its reason and the check that the reason holds for every lamp in it (the kinds the live read of 2026-12-18 named).</summary>
    private static readonly (string Reason, Func<A350MapLamp, bool> Holds, string[] Nodes)[] NotOffered =
    {
        ("a position marker of the ND mode or range knob: the knob's row says the position",
            l => l.Node.EndsWith("_PANEL_LIGHT", StringComparison.Ordinal) && l.Node.StartsWith("EFIS_", StringComparison.Ordinal),
            new[]
            {
                "EFIS_MODE_LEFT_SEQ1_PANEL_LIGHT", "EFIS_MODE_LEFT_SEQ2_PANEL_LIGHT", "EFIS_MODE_LEFT_SEQ3_PANEL_LIGHT",
                "EFIS_MODE_LEFT_SEQ4_PANEL_LIGHT", "EFIS_MODE_LEFT_SEQ5_PANEL_LIGHT", "EFIS_MODE_RIGHT_SEQ1_PANEL_LIGHT",
                "EFIS_MODE_RIGHT_SEQ2_PANEL_LIGHT", "EFIS_MODE_RIGHT_SEQ3_PANEL_LIGHT", "EFIS_MODE_RIGHT_SEQ4_PANEL_LIGHT",
                "EFIS_MODE_RIGHT_SEQ5_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ1_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ2_PANEL_LIGHT",
                "EFIS_RANGE_LEFT_SEQ3_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ4_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ5_PANEL_LIGHT",
                "EFIS_RANGE_LEFT_SEQ6_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ7_PANEL_LIGHT", "EFIS_RANGE_LEFT_SEQ8_PANEL_LIGHT",
                "EFIS_RANGE_RIGHT_SEQ1_PANEL_LIGHT", "EFIS_RANGE_RIGHT_SEQ2_PANEL_LIGHT", "EFIS_RANGE_RIGHT_SEQ3_PANEL_LIGHT",
                "EFIS_RANGE_RIGHT_SEQ4_PANEL_LIGHT", "EFIS_RANGE_RIGHT_SEQ5_PANEL_LIGHT", "EFIS_RANGE_RIGHT_SEQ6_PANEL_LIGHT",
                "EFIS_RANGE_RIGHT_SEQ7_PANEL_LIGHT", "EFIS_RANGE_RIGHT_SEQ8_PANEL_LIGHT",
            }),
        ("a backlight: the display keys' only light reads the integral panel lighting (INI_CKPT_LT_INTEG), on whenever the lighting is up",
            l => Inputs(l).SequenceEqual(new[] { A350Lamp.IntegralLightingVar }),
            new[]
            {
                "DISPLAY_EFIS_LEFT_DOWN_BRT_SEQ1_LIGHT", "DISPLAY_EFIS_LEFT_DOWN_CNST_SEQ1_LIGHT",
                "DISPLAY_EFIS_LEFT_UP_BRT_SEQ1_LIGHT", "DISPLAY_EFIS_LEFT_UP_CNST_SEQ1_LIGHT",
                "DISPLAY_EFIS_RIGHT_DOWN_BRT_SEQ1_LIGHT", "DISPLAY_EFIS_RIGHT_DOWN_CNST_SEQ1_LIGHT",
                "DISPLAY_EFIS_RIGHT_UP_BRT_SEQ1_LIGHT", "DISPLAY_EFIS_RIGHT_UP_CNST_SEQ1_LIGHT",
                "DISPLAY_OIS_LEFT_DOWN_BRT_SEQ1_LIGHT", "DISPLAY_OIS_LEFT_DOWN_CNST_SEQ1_LIGHT", "DISPLAY_OIS_LEFT_UP_BRT_SEQ1_LIGHT",
                "DISPLAY_OIS_LEFT_UP_CNST_SEQ1_LIGHT", "DISPLAY_OIS_RIGHT_DOWN_BRT_SEQ1_LIGHT",
                "DISPLAY_OIS_RIGHT_DOWN_CNST_SEQ1_LIGHT", "DISPLAY_OIS_RIGHT_UP_BRT_SEQ1_LIGHT",
                "DISPLAY_OIS_RIGHT_UP_CNST_SEQ1_LIGHT", "DISPLAY_PFDND_MFD_DOWN_BRT_SEQ1_LIGHT",
                "DISPLAY_PFDND_MFD_DOWN_CNST_SEQ1_LIGHT", "DISPLAY_PFDND_MFD_UP_BRT_SEQ1_LIGHT",
                "DISPLAY_PFDND_MFD_UP_CNST_SEQ1_LIGHT", "DISPLAY_SD_DOWN_BRT_SEQ1_LIGHT", "DISPLAY_SD_DOWN_CNST_SEQ1_LIGHT",
                "DISPLAY_SD_UP_BRT_SEQ1_LIGHT", "DISPLAY_SD_UP_CNST_SEQ1_LIGHT", "DISPLAY_EFIS_LEFT_PWR_SEQ1_LIGHT",
                "DISPLAY_EFIS_RIGHT_PWR_SEQ1_LIGHT", "DISPLAY_OIS_LEFT_PWR_SEQ1_LIGHT", "DISPLAY_OIS_RIGHT_PWR_SEQ1_LIGHT",
                "DISPLAY_PFDND_MFD_PWR_SEQ1_LIGHT", "DISPLAY_SD_PWR_SEQ1_LIGHT",
            }),
        ("a second legend lit by the same rule as the first (ATC MSG, AUTOLAND, MASTER WARN): its first legend is the one light",
            l => Offered.Any(o => o.Node == l.Node.Replace("_SEQ2_", "_SEQ1_")),
            new[]
            {
                "FCU_ATC_MSG_LEFT_SEQ2_LIGHT", "FCU_ATC_MSG_RIGHT_SEQ2_LIGHT", "FCU_AUTO_LAND_LEFT_SEQ2_LIGHT",
                "FCU_AUTO_LAND_RIGHT_SEQ2_LIGHT", "FCU_MASTER_WARNING_LEFT_SEQ2_LIGHT", "FCU_MASTER_WARNING_RIGHT_SEQ2_LIGHT",
            }),
        ("a legend that reads nothing but its own switch's state (the OFF, ON and AVAIL words of the batteries, generators, packs, "
            + "bleeds, PRIM and SEC and the like): the row already says it",
            l => Inputs(l).Length == 1 && Map.Controls.Any(c => c.StateVarName == Inputs(l)[0] && PlacedControlIds.Contains(c.Id)),
            new[]
            {
                "AIR_APU_BLEED_SEQ2_LIGHT", "AIR_ENG_BLEED_1_SEQ2_LIGHT", "AIR_ENG_BLEED_2_SEQ2_LIGHT", "AIR_HOT_AIR_1_SEQ2_LIGHT",
                "AIR_HOT_AIR_2_SEQ2_LIGHT", "AIR_PACK_1_SEQ2_LIGHT", "AIR_PACK_2_SEQ2_LIGHT", "AIR_RAM_AIR_SEQ2_LIGHT",
                "ANTI_ICE_ENG_LEFT_SEQ2_LIGHT", "ANTI_ICE_ENG_RIGHT_SEQ2_LIGHT",
                "ANTI_ICE_PROBE_WINDOW_HEAT_SEQ2_LIGHT", "ANTI_ICE_WING_SEQ2_LIGHT", "APU_MASTER_SWITCH_SEQ2_LIGHT",
                "CABIN_LANDSCAPE_CAMERA_SEQ2_LIGHT", "CABIN_MOBILE_COM_SEQ2_LIGHT", "CABIN_PRESS_ALTITUDE_MODE_SEQ2_LIGHT",
                "CABIN_PRESS_DITCHING_SEQ2_LIGHT", "CABIN_PRESS_VS_MODE_SEQ2_LIGHT", "CAB_SMOKE_IFEC_SEQ2_LIGHT",
                "CARGO_AIR_COND_AFT_ISOL_VALVE_SEQ2_LIGHT", "CARGO_AIR_COND_BULK_ISOL_VALVE_SEQ2_LIGHT",
                "CARGO_AIR_COND_FWD_ISOL_VALVE_SEQ2_LIGHT", "CARGO_AIR_COND_HEATER_SEQ2_LIGHT", "ELEC_BAT_1_SEQ2_LIGHT",
                "ELEC_BAT_2_SEQ2_LIGHT", "ELEC_BAT_EMER_1_SEQ2_LIGHT", "ELEC_BAT_EMER_2_SEQ2_LIGHT", "ELEC_BUS_TIE_SEQ2_LIGHT",
                "ELEC_COMMERCIAL_1_SEQ2_LIGHT", "ELEC_COMMERCIAL_2_SEQ2_LIGHT", "ELEC_ELM_SEQ2_LIGHT", "ELEC_GALLEY_SEQ2_LIGHT",
                "ELEC_GEN_1A_SEQ2_LIGHT", "ELEC_GEN_1B_SEQ2_LIGHT", "ELEC_GEN_2A_SEQ2_LIGHT", "ELEC_GEN_2B_SEQ2_LIGHT",
                "ELEC_GEN_APU_SEQ2_LIGHT", "ELEC_PAX_SYS_SEQ2_LIGHT", "ELEC_SIDE_ISOL_SEQ2_LIGHT", "EMER_ELEC_GEN_FAULT_SEQ2_LIGHT",
                "ENG_MAN_START_1_SEQ2_LIGHT", "ENG_MAN_START_2_SEQ2_LIGHT", "EVAC_COMMAND_SEQ2_LIGHT", "FCTL_PRIM_1_SEQ2_LIGHT",
                "FCTL_PRIM_2_SEQ2_LIGHT", "FCTL_PRIM_3_SEQ2_LIGHT", "FCTL_SEC_1_SEQ2_LIGHT", "FCTL_SEC_2_SEQ2_LIGHT",
                "FCTL_SEC_3_SEQ2_LIGHT", "FCU_FD_SEQ1_LIGHT", "FUEL_CROSSFEED_A_SEQ2_LIGHT", "FUEL_CROSSFEED_B_SEQ2_LIGHT",
                "FUEL_CTR_TANK_FEED_SEQ2_LIGHT", "FUEL_PUMP_CTR_TANK_LEFT_SEQ2_LIGHT", "FUEL_PUMP_CTR_TANK_RIGHT_SEQ2_LIGHT",
                "FUEL_PUMP_LEFT_TANK_MAIN_SEQ2_LIGHT", "FUEL_PUMP_LEFT_TANK_STBY_SEQ2_LIGHT", "FUEL_PUMP_RIGHT_TANK_MAIN_SEQ2_LIGHT",
                "FUEL_PUMP_RIGHT_TANK_STBY_SEQ2_LIGHT", "FUEL_TANK_TRANSFER_LEFT_SEQ2_LIGHT", "FUEL_TANK_TRANSFER_RIGHT_SEQ2_LIGHT",
                "GND_HYD_GREEN_ELEC_PUMP_SEQ2_LIGHT", "GND_HYD_YELLOW_ELEC_PUMP_SEQ2_LIGHT", "HYD_PUMP_ENG_1_GREEN_SEQ2_LIGHT",
                "HYD_PUMP_ENG_1_YELLOW_SEQ2_LIGHT", "HYD_PUMP_ENG_2_GREEN_SEQ2_LIGHT", "HYD_PUMP_ENG_2_YELLOW_SEQ2_LIGHT",
                "JETTISON_ACTIVE_SEQ2_LIGHT", "JETTISON_ARM_SEQ2_LIGHT", "LDG_BRK_HOT_SEQ2_LIGHT",
                "MAINT_CKPT_DOOR_LOCKG_SYS_SEQ2_LIGHT", "MAINT_ELEC_REMOTE_CB_CTRL_SEQ2_LIGHT",
                "MAINT_ENG_FADEC_GND_POWER_1_SEQ2_LIGHT", "MAINT_ENG_FADEC_GND_POWER_2_SEQ2_LIGHT", "MAINT_FUEL_REFUEL_SEQ2_LIGHT",
                "MAINT_TOW_ON_BAT_POWER_SEQ2_LIGHT",
                "OIS_CAB_DATA_SEQ2_LIGHT", "OIS_GATELINK_SEQ2_LIGHT", "OIS_TO_ANVCS_SEQ2_LIGHT", "OXYGEN_CREW_SUPPLY_SEQ2_LIGHT",
                "OXYGEN_PAX_SEQ1_LIGHT", "RCD_RCDR_GND_CTRL_SEQ2_LIGHT", "SIGNS_EMER_EXIT_OFF_LIGHT", "SURV_ROW_ROP_SEQ2_LIGHT",
                "SURV_TO_SURV_SEQ2_LIGHT", "TAWS_GS_MODE_OFF_SEQ1_LIGHT", "VENT_AVNCS_EXTRACT_SEQ2_LIGHT",
                "VENT_CABIN_FANS_SEQ2_LIGHT", "VENT_COOLING_SEQ2_LIGHT",
            }),
        // Measured 2026-12-19: PRINTER_STATUS_1 lit while L:INI_PRINTER_STATUS_1 is 0,
        // _2 while L:INI_PRINTER_STATUS_2 is 1; both variables read 0 with the printer idle on AC power. What each light tells
        // needs a print (plan 03), so neither is offered yet.
        ("the printer's two status lights: each reads only its own INI_PRINTER_STATUS_n, both 0 with the printer idle; what they tell needs a print (plan 03)",
            l => Inputs(l).SequenceEqual(new[] { l.Node.StartsWith("PRINTER_STATUS_SEQ1", StringComparison.Ordinal)
                ? "INI_PRINTER_STATUS_1" : "INI_PRINTER_STATUS_2" }),
            new[] { "PRINTER_STATUS_SEQ1_LIGHT", "PRINTER_STATUS_SEQ2_LIGHT" }),
        // The owner, 2026-12-21 ([A350-45]): a control that serves no function in the sim has no row, and a light is shown on
        // its control's row, so these went with their rows. Six read their own switch's state alone; the EMER call's upper
        // legend (INI_CALLS_EMER_CALL) and the oxygen reset's two (INI_OXYGEN_RESET_FAULT, INI_OXYGEN_RESET_ON) read a variable
        // of their own, and were "EMER call light", "Oxygen reset fault light" and "Oxygen reset on light" until then.
        ("a light of a control with no row (A350PanelLayout.NoFunctionControls): nothing but this light reads what the control writes",
            l => A350PanelLayout.NoFunctionControls.Any(id => l.Node.StartsWith(id + "_SEQ", StringComparison.Ordinal)
                && Map.Find("AIRLINER_" + id) != null && !PlacedControlIds.Contains("AIRLINER_" + id)),
            new[]
            {
                "AIR_WINDSHIELD_DEFOG_SEQ2_LIGHT", "CALLS_EMER_SEQ1_LIGHT", "CALLS_EMER_SEQ2_LIGHT", "MAINT_APU_ECON_MODE_SEQ2_LIGHT",
                "MAINT_COM_GND_CONNECTION_SEQ2_LIGHT", "MAINT_GROUND_HF_DATALINK_SEQ2_LIGHT", "MAINT_OXYGEN_RESET_SEQ1_LIGHT",
                "MAINT_OXYGEN_RESET_SEQ2_LIGHT", "MAINT_SVCE_INT_OVRD_SEQ2_LIGHT",
            }),
    };

    /// <summary>The controls of the rows the app offers (every panel of the curated sections).</summary>
    private static readonly HashSet<string> PlacedControlIds = new(
        IniBuildsA350Definition.CuratedSections.SelectMany(s => A350PanelLayout.Place(Map).Structure[s])
            .SelectMany(p => A350PanelLayout.Place(Map).RowsByPanel[p]).Select(r => r.Control?.Id).OfType<string>(), StringComparer.Ordinal);

    /// <summary>A map lamp is a light on a placed row, an indicator the app names itself, or on this list with its reason, and the
    /// reason holds for it.</summary>
    [Fact]
    public void Every_lamp_belongs_to_a_placed_control_or_is_listed()
    {
        var offered = Offered.Select(l => l.Node).ToHashSet(StringComparer.Ordinal);
        var listed = NotOffered.SelectMany(g => g.Nodes).ToList();
        Assert.Equal(listed.Count, listed.Distinct(StringComparer.Ordinal).Count());
        var unlisted = Map.Lamps.Select(l => l.Node).Where(n => !offered.Contains(n) && !listed.Contains(n)).ToList();
        Assert.True(unlisted.Count == 0, "not offered and not listed: " + string.Join(", ", unlisted));
        var both = listed.Where(offered.Contains).ToList();
        Assert.True(both.Count == 0, "listed as not offered, but offered: " + string.Join(", ", both));
        var unknown = listed.Where(n => Map.Lamps.All(l => l.Node != n)).ToList();
        Assert.True(unknown.Count == 0, "listed, but not a lamp of the map: " + string.Join(", ", unknown));
        foreach (var (reason, holds, nodes) in NotOffered)
        {
            var wrong = nodes.Where(n => !holds(Map.Lamps.Single(l => l.Node == n))).ToList();
            Assert.True(wrong.Count == 0, $"listed as \"{reason}\", but it does not hold for: " + string.Join(", ", wrong));
        }
        // 154 at 2.0.0, plus the six display power keys' backlights, less the SD knob's light: 159. Plus, since 2026-12-21, the
        // three lights (the EMER call's upper legend, the oxygen reset's two) whose control has no row any more ([A350-45]).
        Assert.Equal(162, listed.Count);
    }

    /// <summary>[A350-45]: no light is offered for a control that has no row. The pedestal door panel's OPEN and FAULT lights
    /// are the one exception, by name: they show the door itself, and stand with its rows (the Indicators table).</summary>
    [Fact]
    public void A_control_with_no_row_shows_no_light()
    {
        var controls = A350PanelLayout.NoFunctionControls.Select(id => "AIRLINER_" + id).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(Offered, l => l.ControlId != null && controls.Contains(l.ControlId));
        Assert.Equal(new[] { "Cockpit door open light", "Cockpit door fault light" },
            Offered.Where(l => A350PanelLayout.NoFunctionControls.Any(id => l.Node.StartsWith(id + "_", StringComparison.Ordinal)))
                .Select(l => l.Name));
        Assert.DoesNotContain(Offered, l => l.Name is "EMER call light" or "Oxygen reset fault light" or "Oxygen reset on light");
    }

    // ECAM_SD_SEQ1_LIGHT (rule (L:ECAM_CURRENT_STATUS)) is the light of the ECAM control panel's SD knob, which no placed control's
    // name prefixes: measured 2026-12-19, 1 while a system page the pilot chose is shown (ENG, APU, EL/DC, WHEEL), 0 on the
    // automatic page and with the status page alone.
    [Fact]
    public void The_sd_knobs_light_is_offered_on_the_ecam_control_panel()
    {
        var lamp = Assert.Single(Offered, l => l.Node == "ECAM_SD_SEQ1_LIGHT");
        Assert.Equal(("ECAM Control Panel", "SD knob light"), (lamp.Panel, lamp.Name));
        Assert.Equal(new[] { "ECAM_CURRENT_STATUS" }, lamp.Rule.Inputs);
        Func<double, Func<string, double?>> read = status => key =>
            key == lamp.Key ? status : key == A350PanelLamps.DcPowerKey ? 1 : key == A350PanelLamps.AnnLtKey ? 1 : null;
        Assert.True(lamp.IsLit(read(1)));
        Assert.False(lamp.IsLit(read(0)));
    }

    // A zero-input rule is no backlight: "all inputs are the integral lighting" is true of an empty list.
    [Fact]
    public void A_rule_with_no_input_is_not_a_backlight()
    {
        Assert.False(A350PanelLamps.IsBacklight(A350LampRule.Parse("1")));
        Assert.True(A350PanelLamps.IsBacklight(A350LampRule.Parse("(L:INI_CKPT_LT_INTEG)")));
        Assert.False(A350PanelLamps.IsBacklight(A350LampRule.Parse("(L:INI_CKPT_LT_INTEG) (L:INI_X) and")));
    }

    // The 26 EFIS key lights read the side's gate first (INI_EFIS_L_AVAIL, INI_EFIS_R_AVAIL, multiplied into every rule): a gate
    // never names a light, the keys' own are "<side> CSTR light" (live 2026-12-18; they were "... available light").
    [Theory]
    [InlineData("EFIS_TSK_1_LEFT_SEQ1_LIGHT", "Captain CSTR light")]
    [InlineData("EFIS_TSK_5_RIGHT_SEQ1_LIGHT", "First officer ARPT light")]
    [InlineData("EFIS_BSK_2_LEFT_SEQ2_LIGHT", "Captain WX light")]   // its other variable, INI_WXR_ON, is no ON legend
    [InlineData("EFIS_LS_RIGHT_SEQ1_LIGHT", "First officer LS light")]
    public void An_efis_gate_never_names_a_light(string node, string name) =>
        Assert.Equal(name, Assert.Single(Offered, l => l.Node == node).Name);

    [Fact]
    public void No_efis_key_light_is_called_available()
    {
        var efis = Offered.Where(l => l.Panel is "EFIS Captain" or "EFIS First Officer").ToList();
        Assert.Equal(26, efis.Count);
        Assert.DoesNotContain(efis, l => l.Name.Contains("available", StringComparison.OrdinalIgnoreCase));
    }

    // OIS ON CENTER's second legend is ON (INI_DU_OIS_ON_CENTER_ON_L/_R), its first INOP; DISPLAY CYCLE's only legend is AVAIL
    // (INI_DU_DISPLAY_CYCLE_AVAIL_L/_R): named by the table's one convention (ON and AVAIL as "on" and "available", like
    // "EXT 1 on light" and "APU start available light"; INOP stays INOP), never "lower legend".
    [Theory]
    [InlineData("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT_SEQ1_LIGHT", "Captain OIS on center INOP light")]
    [InlineData("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT_SEQ2_LIGHT", "Captain OIS on center on light")]
    [InlineData("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT_SEQ1_LIGHT", "First officer OIS on center INOP light")]
    [InlineData("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT_SEQ2_LIGHT", "First officer OIS on center on light")]
    [InlineData("OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT_SEQ1_LIGHT", "Captain display cycle available light")]
    [InlineData("OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT_SEQ1_LIGHT", "First officer display cycle available light")]
    public void A_transfer_keys_legends_are_named_as_the_cockpit_shows_them(string node, string name) =>
        Assert.Equal(name, Assert.Single(Offered, l => l.Node == node).Name);

    // The six display power keys' only light reads INI_CKPT_LT_INTEG, the panel's integral lighting: a backlight, lit whenever the
    // panel lighting is up, not an annunciator; no light is offered for it.
    [Theory]
    [InlineData("DISPLAY_OIS_LEFT_PWR_SEQ1_LIGHT")] [InlineData("DISPLAY_OIS_RIGHT_PWR_SEQ1_LIGHT")]
    [InlineData("DISPLAY_EFIS_LEFT_PWR_SEQ1_LIGHT")] [InlineData("DISPLAY_EFIS_RIGHT_PWR_SEQ1_LIGHT")]
    [InlineData("DISPLAY_PFDND_MFD_PWR_SEQ1_LIGHT")] [InlineData("DISPLAY_SD_PWR_SEQ1_LIGHT")]
    public void A_backlight_is_not_offered_as_a_light(string node)
    {
        Assert.Contains(Map.Lamps, l => l.Node == node && l.State == "(L:INI_CKPT_LT_INTEG)");
        Assert.DoesNotContain(Offered, l => l.Node == node);
        Assert.DoesNotContain(Offered, l => l.Rule.Inputs.Contains("INI_CKPT_LT_INTEG"));
    }
}
