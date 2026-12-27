using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Where each A350 control sits and what it is called, from the generated map.</summary>
public class A350PanelLayoutTests
{
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());

    private static A350PlacedRow Row(string panel, string key) => Placement.RowsByPanel[panel].Single(r => r.Key == key);

    /// <summary>[A350-44] (the owner, 2026-12-21, "not in checklist order ... a lot of searching"): a section's panels stand as the
    /// First Officer's flows first touch them (the cockpit preparation's electrics, ADIRS, oxygen, fire test, recorder,
    /// lights and signs, then anti ice, air, APU and fuel), then the panels no flow touches; until then they followed the A380's
    /// order. Wipers stands after Signs, never first, though the flow checks the wipers before anything else (the owner,
    /// 2026-12-21: "that part of the FO flow is just a safety check"). Each section's order is pinned where its panels are
    /// tested: the glareshield's, the pedestal's and the cockpit's in their own classes.</summary>
    [Fact]
    public void The_overhead_panels_follow_the_first_officers_flows()
    {
        Assert.Equal(new[]
        {
            "ELEC", "ADIRS", "Oxygen", "Fire", "Recorder and ELT", "Exterior Lighting", "Interior Lighting", "Signs", "Wipers",
            "Anti Ice", "Air", "APU", "Fuel", "Calls", "Pressurization", "Ventilation", "Cargo Air", "Hydraulics",
            "Flight Control Computers", "Engine FADEC and Manual Start", "Cargo and Cabin Smoke", "Evacuation", "Surveillance",
            "Cabin", "OIS", "Maintenance",
        }, Placement.Structure["Overhead"]);
    }

    /// <summary>[A350-44]: the instrument panel's panels in the flows' order, one Display Power panel for the six keys, one for
    /// those displays' brightness and contrast keys, and each pilot's side panel; the two Individual Panels hold no row
    /// (<see cref="A_control_that_serves_no_function_has_no_row"/>).</summary>
    [Fact]
    public void The_instrument_panels_follow_the_first_officers_flows()
    {
        Assert.Equal(new[]
        {
            "Gear", "Autobrake", "ISIS", "SND", "Source Switching", "Display Power", "Display Brightness", "Captain Side Panel",
            "First Officer Side Panel",
        }, Placement.Structure["Instrument"]);
    }

    [Fact]
    public void The_exterior_panels_stand_in_their_order()
    {
        Assert.Equal(new[] { "Ground Services", "Service Hatches", "Gear Bays", "Engine Cowlings and Covers", "Refuel" }, Placement.Structure["Exterior"]);
    }

    private static bool HoldsBothPilots(IEnumerable<A350PlacedRow> rows) =>
        rows.Any(r => A350PanelLayout.SideRank(r.Name) == 1) && rows.Any(r => A350PanelLayout.SideRank(r.Name) == 2);

    /// <summary>[A350-44] (the owner, 2026-12-21, reversing the ruling of 2026-10-27, "no panel holds both pilots' controls"): one
    /// app panel per cockpit panel. The cockpit panels both pilots' controls sit on are one panel each; the displays' brightness and
    /// contrast keys, 24 rows beside the power keys the flows press, are one of their own.</summary>
    [Fact]
    public void A_cockpit_panel_both_pilots_work_is_one_panel()
    {
        Assert.Equal(new[]
        {
            "Wipers", "Warnings", "HUD", "Loudspeakers and Table Lights", "Display Power", "Display Brightness", "ECAM Control Panel",
            "Weather Radar", "Display Transfer", "Sun Shades", "Sidesticks and Tillers", "Tables", "EFB",
        }, Placement.Structure.Values.SelectMany(p => p).Where(p => HoldsBothPilots(Placement.RowsByPanel[p])));
    }

    /// <summary>[A350-44]: only the oxygen masks are still split by seat, each mask worked from its own seat. The panels that hold
    /// one pilot's rows and nothing else are those two and the panels the cockpit itself has one of per pilot: the side panel, the
    /// RMP (its tuning and its audio panel) and the seat. (Each pilot's EFIS panel is the cockpit's own too; its typed QNH row is
    /// named by its unit, not by its pilot.) A panel split by side again would show up here.</summary>
    [Fact]
    public void Only_the_oxygen_masks_are_split_by_seat()
    {
        var ofOnePilot = Placement.Structure.Values.SelectMany(p => p).Where(p =>
            Placement.RowsByPanel[p].All(r => A350PanelLayout.SideRank(r.Name) == 1)
            || Placement.RowsByPanel[p].All(r => A350PanelLayout.SideRank(r.Name) == 2));
        Assert.Equal(new[]
        {
            "Captain Side Panel", "First Officer Side Panel", "Captain RMP", "Captain RMP audio", "First Officer RMP",
            "First Officer RMP audio", "Captain Oxygen Mask", "First Officer Oxygen Mask", "Captain Seat", "First Officer Seat",
        }, ofOnePilot);
        Assert.Equal(new[] { "Captain Oxygen Mask", "First Officer Oxygen Mask", "Observer Oxygen Masks" },
            Placement.Structure["Cockpit"].Where(p => p.Contains("Oxygen Mask", StringComparison.Ordinal)));
    }

    /// <summary>[A350-44]: in a panel both pilots' controls sit on, the rows both share stand first, then the captain's, then the
    /// first officer's, each group in the cockpit file's order (the order the split panels stood in).</summary>
    [Fact]
    public void A_both_pilot_panel_holds_the_shared_rows_then_the_captains_then_the_first_officers()
    {
        var fileOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var control in A350Levers.Merge(A350ControlMap.Load().Controls))
            fileOrder.TryAdd(control.Id, fileOrder.Count);
        foreach (var (panel, rows) in Placement.RowsByPanel.Where(p => HoldsBothPilots(p.Value)))
        {
            var ranks = rows.Select(r => A350PanelLayout.SideRank(r.Name)).ToList();
            Assert.True(ranks.SequenceEqual(ranks.OrderBy(r => r)), $"{panel}: {string.Join(", ", rows.Select(r => r.Name))}");
            foreach (var side in rows.Where(r => A350PanelLayout.SideRank(r.Name) != 0).GroupBy(r => A350PanelLayout.SideRank(r.Name)))
            {
                var places = side.Select(r => fileOrder[r.Control!.Id]).ToList();
                Assert.True(places.SequenceEqual(places.OrderBy(i => i)), $"{panel}: {string.Join(", ", side.Select(r => r.Name))}");
            }
        }
        // Named: the shared ECAM keys before either pilot's, the two radar systems before either pilot's knobs.
        var ecam = Placement.RowsByPanel["ECAM Control Panel"].Select(r => r.Name).ToList();
        Assert.Equal("System display page", ecam[0]);
        Assert.True(ecam.IndexOf("ECAM WHEEL") < ecam.IndexOf("Captain ECAM checklist"));
        Assert.True(ecam.IndexOf("Captain ECAM clear") < ecam.IndexOf("First officer ECAM checklist"));
        Assert.Equal(new[] { "Weather radar system 1", "Weather radar system 2", "Captain weather radar elevation increase" },
            Placement.RowsByPanel["Weather Radar"].Take(3).Select(r => r.Name));
    }

    /// <summary>[A350-44], [A350-25]: a row of a both-pilot panel keeps its full name there, its pilot first ("Captain wiper"): the
    /// panel names no side, so no label drops one, and each pilot's row has its twin beside it. A panel named for one unit
    /// leaves that unit's word out and nothing else ([A350-47]: "Captain HUD cover" is "Captain cover"), so its label still
    /// starts with the row's pilot.</summary>
    [Fact]
    public void A_row_of_a_both_pilot_panel_carries_its_pilot_in_its_name()
    {
        foreach (var (panel, rows) in Placement.RowsByPanel.Where(p => HoldsBothPilots(p.Value)))
        {
            Assert.All(rows, r =>
            {
                string? label = A350PanelLayout.PanelLabelFor(panel, r.Name);
                if (!A350PanelLayout.PanelWords.ContainsKey(panel)) Assert.Null(label);
                Assert.Equal(A350PanelLayout.SideRank(r.Name), A350PanelLayout.SideRank(label ?? r.Name));
            });
            var captains = rows.Where(r => A350PanelLayout.SideRank(r.Name) == 1).Select(r => r.Name.Substring("Captain ".Length));
            var firstOfficers = rows.Where(r => A350PanelLayout.SideRank(r.Name) == 2).Select(r => r.Name.Substring("First officer ".Length));
            Assert.Equal(captains, firstOfficers);   // the same rows in the same order, named apart by the pilot alone
        }
        Assert.Equal(new[] { "Captain wiper", "First officer wiper" }, Placement.RowsByPanel["Wipers"].Select(r => r.Name));
    }

    /// <summary>A control with no side that a later map adds to a both-pilot panel's group joins that panel at its head, before
    /// both pilots' rows ([A350-44]: the shared rows first), wherever the map lists it; the panel keeps its place in the section.
    /// Until 2026-12-21 the group was split by side and such a control kept the shared panel in its place (review 2026-10-29).</summary>
    [Fact]
    public void A_control_with_no_side_on_a_both_pilot_group_stands_first_in_its_panel()
    {
        var test = new A350Control
        {
            Id = "AIRLINER_WIPER_TEST", Key = "A350_WIPER_TEST", Area = "OVERHEAD", Panel = "WIPERS", Title = "WIPER TEST",
            Kind = A350Kinds.Button,
        };
        Assert.Equal(("Overhead", "Wipers"), (A350PanelLayout.SectionFor(test), A350PanelLayout.PanelFor(test)));
        var placed = A350PanelLayout.Place(new A350ControlMap { Controls = A350ControlMap.Load().Controls.Append(test).ToList() });
        Assert.Equal(new[] { "Wiper test", "Captain wiper", "First officer wiper" }, placed.RowsByPanel["Wipers"].Select(r => r.Name));
        Assert.Equal(Placement.Structure["Overhead"], placed.Structure["Overhead"]);   // no panel of its own, "Wipers" still in its place
    }

    /// <summary>The same on the one group still split by seat, the oxygen masks: a control with no side stays on the shared part
    /// (the observers' masks), which keeps its place after the two pilots' masks, never at the end of the section (review
    /// 2026-10-29).</summary>
    [Fact]
    public void A_control_with_no_side_on_the_split_group_keeps_the_shared_panel_in_its_place()
    {
        var test = new A350Control
        {
            Id = "AIRLINER_OXY_SUPPLY_TEST", Key = "A350_OXY_SUPPLY_TEST", Area = "MISC", Panel = "OXYGEN_TEST", Title = "SUPPLY TEST",
            Kind = A350Kinds.Button,
        };
        Assert.Equal(("Cockpit", "Observer Oxygen Masks"), (A350PanelLayout.SectionFor(test), A350PanelLayout.PanelFor(test)));
        var placed = A350PanelLayout.Place(new A350ControlMap { Controls = A350ControlMap.Load().Controls.Append(test).ToList() });
        Assert.Equal(Placement.Structure["Cockpit"], placed.Structure["Cockpit"]);
        Assert.Equal("Supply test", placed.RowsByPanel["Observer Oxygen Masks"][^1].Name);
    }

    [Fact]
    public void A_side_panel_holds_only_its_sides_rows()
    {
        foreach (var (panel, rows) in Placement.RowsByPanel)
        {
            if (panel.StartsWith("Captain ", StringComparison.Ordinal))
                Assert.All(rows, r => Assert.StartsWith("Captain ", r.Name));
            if (panel.StartsWith("First Officer ", StringComparison.Ordinal))
                Assert.All(rows, r => Assert.StartsWith("First officer ", r.Name));
        }
    }

    [Fact]
    public void Sections_come_in_cockpit_order()
    {
        Assert.Equal(new[] { "Overhead", "Glareshield", "Instrument", "Pedestal", "Cockpit", "Exterior" }, Placement.Structure.Keys);
    }

    [Fact]
    public void A_toggle_row_offers_its_positions_in_sentence_case()
    {
        var bat = Row("ELEC", "A350_ELEC_BAT_1");
        Assert.Equal("BAT 1", bat.Name);
        Assert.Equal(A350RowAction.Set, bat.Action);
        Assert.Equal(new Dictionary<double, string> { [0] = "Off", [1] = "On" }, bat.Positions);
    }

    [Fact]
    public void A_selector_keeps_the_tooltip_words_by_state_value()
    {
        Assert.Equal(new Dictionary<double, string> { [0] = "On", [1] = "Auto", [2] = "Off" },
            Row("Signs", "A350_SIGNS_SEAT_BELTS").Positions);
    }

    [Fact]
    public void Sentence_long_position_words_read_as_the_switch_is_marked()
    {
        Assert.Equal(new Dictionary<double, string> { [0] = "1", [1] = "2", [2] = "Off" }, Row("Exterior Lighting", "A350_LIGHTS_EXT_NAV").Positions);
        Assert.Equal(new Dictionary<double, string> { [0] = "T.O", [1] = "Taxi", [2] = "Off" }, Row("Exterior Lighting", "A350_LIGHTS_EXT_NOSE").Positions);
    }

    [Fact]
    public void Misnamed_and_shared_titles_are_named_apart()
    {
        Assert.Equal("ENG 1 bleed", Row("Air", "A350_AIR_ENG_BLEED_1").Name);
        Assert.Equal("ENG 2 FADEC GND PWR", Row("Engine FADEC and Manual Start", "A350_MAINT_ENG_FADEC_GND_POWER_2").Name);
        Assert.Equal("Captain wiper", Row("Wipers", "A350_WIPER_LEFT").Name);
        Assert.Equal("First officer wiper", Row("Wipers", "A350_WIPER_RIGHT").Name);
        Assert.Equal("ENG 2 agent 1", Row("Fire", "A350_FIRE_ENG_2_AGENT_1").Name);
    }

    [Fact]
    public void Jettison_controls_sit_on_the_fuel_panel()
    {
        Assert.Contains(Placement.RowsByPanel["Fuel"], r => r.Key == "A350_JETTISON_ARM");
        Assert.DoesNotContain(Placement.Structure["Overhead"], p => p == "Fuel Jettison");
    }

    [Fact]
    public void Overhead_guard_covers_are_not_rows()
    {
        var overhead = Placement.Structure["Overhead"].SelectMany(p => Placement.RowsByPanel[p]);
        Assert.DoesNotContain(overhead, r => r.Key.EndsWith("_COVER", StringComparison.Ordinal));
    }

    [Fact]
    public void Buttons_and_hold_buttons_are_presses()
    {
        Assert.Equal(A350RowAction.Press, Row("APU", "A350_APU_START").Action);
        Assert.Equal(A350RowAction.Press, Row("Fire", "A350_FIRE_TEST").Action);
    }

    [Fact]
    public void An_encoder_whose_value_is_not_shown_is_an_increase_and_a_decrease_row()
    {
        var rows = Placement.RowsByPanel.Values.SelectMany(r => r).Where(r => r.Control?.Id == "AIRLINER_WXR_GAIN_LEFT").ToList();
        Assert.Equal(new[] { A350RowAction.Increase, A350RowAction.Decrease }, rows.Select(r => r.Action));
    }

    [Fact]
    public void An_encoder_whose_value_is_shown_is_one_typed_row_in_its_place()
    {
        var rows = Placement.RowsByPanel["Pressurization"];
        var typed = Assert.Single(rows, r => r.Control?.Id == "AIRLINER_CABIN_PRESS_ALTITUDE_TARGET");
        Assert.Equal(("A350_CABIN_ALT_TARGET_SET", "Cabin altitude target (feet)", A350RowAction.Typed), (typed.Key, typed.Name, typed.Action));
        Assert.Equal(0, rows.IndexOf(typed));   // where its increase row was
    }

    /// <summary>A 2.0.x update that adds a control nobody placed fails here and names it. A control is in one of five states:
    /// placed (a panel row), hidden (<c>HiddenControls</c>), deferred (<c>DeferredPanels</c>), without a
    /// function in the sim (<c>NoFunctionControls</c>, [A350-45]), or not a row by its kind (a cover, a control the map cannot
    /// drive, an RMP's screen key, which the RMP window presses). A placed control is in none of the others.</summary>
    [Fact]
    public void Every_map_control_is_placed_hidden_deferred_or_without_a_function()
    {
        var map = A350ControlMap.Load();
        var placed = Placement.RowsByPanel.Values.SelectMany(r => r).Select(r => r.Control?.Id)
            .Where(id => id != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nowhere = new List<string>();
        var twice = new List<string>();
        foreach (var control in map.Controls)
        {
            string id = A350PanelLayout.Short(control.Id);
            // A hand-written lever takes its map entry's place, with its own kind.
            var kind = A350Levers.Merge(new[] { control }).First(c => string.Equals(c.Id, control.Id, StringComparison.OrdinalIgnoreCase)).Kind;
            bool notARow = kind is A350Kinds.Cover or A350Kinds.None
                || (control.Panel == "RMPS" && A350PanelLayout.IsRmpScreenKey(id));
            bool hidden = A350PanelLayout.HiddenControls.Contains(id);
            bool deferred = A350PanelLayout.DeferredPanels.Contains(control.Panel);
            bool noFunction = A350PanelLayout.NoFunctionControls.Contains(id);
            if (!placed.Contains(control.Id) && !hidden && !deferred && !noFunction && !notARow)
                nowhere.Add($"{id} ({control.Area}/{control.Panel}, {control.Kind})");
            if (placed.Contains(control.Id) && (hidden || deferred || noFunction))
                twice.Add(id);
        }
        Assert.True(nowhere.Count == 0, "In none of placed, hidden, deferred, without a function or not a row: " + string.Join(", ", nowhere));
        Assert.True(twice.Count == 0, "Placed though hidden, deferred or without a function: " + string.Join(", ", twice));
    }

    /// <summary>[A350-45] (the owner, 2026-12-21: "controls that do exist in the panel definitions, but don't actually serve any
    /// function in the sim"): the 40 controls whose variables nothing else in the package reads have no row (the last two, 2026-12-24: the refuel panel's APU
    /// EMERGENCY SHUTDOWN button, whose INI_APU_EMER_SHUTDOWN_COMMAND only the panel's own behavior file names, and its guard). Each is a control of
    /// the map (a renamed or removed one fails here), a row by its kind (so it is this set that keeps it off its panel), and on no
    /// panel; no panel is left for the two Individual Panels, whose six controls are all of them.</summary>
    [Fact]
    public void A_control_that_serves_no_function_has_no_row()
    {
        Assert.Equal(new[]
        {
            "AIR_WINDSHIELD_DEFOG", "CALLS_EMER", "CKPT_DOOR", "CVR_ERASE", "CVR_TEST",
            "FUEL_PANEL_APU_EMER", "FUEL_PANEL_APU_EMER_GUARD",
            "INDIV_FOOT_VENT_LEFT", "INDIV_FOOT_VENT_RIGHT", "INDIV_HEATER_LEFT", "INDIV_HEATER_RIGHT",
            "INDIV_LAT_VENT_DEFOG_LEFT", "INDIV_LAT_VENT_DEFOG_RIGHT",
            "MAINT_APU_ECON_MODE", "MAINT_COM_GND_CONNECTION", "MAINT_GROUND_HF_DATALINK", "MAINT_OXYGEN_RESET", "MAINT_SVCE_INT_OVRD",
            "OIS_AVNCS_OIS_LEFT", "OIS_AVNCS_OIS_RIGHT", "OXY_1_N", "OXY_2_N", "OXY_CPT_N", "OXY_FO_N",
            "RCD_ACMS_TRIGGER", "RCD_DFDR_EVENT", "WIPER_RAIN_RPLNT_LEFT", "WIPER_RAIN_RPLNT_RIGHT",
            "WXR_ELEV_LEFT_PULL", "WXR_ELEV_LEFT_PUSH", "WXR_ELEV_RIGHT_PULL", "WXR_ELEV_RIGHT_PUSH",
            "WXR_GAIN_LEFT_PULL", "WXR_GAIN_LEFT_PUSH", "WXR_GAIN_RIGHT_PULL", "WXR_GAIN_RIGHT_PUSH",
            "WXR_VD_AZIM_LEFT_PULL", "WXR_VD_AZIM_LEFT_PUSH", "WXR_VD_AZIM_RIGHT_PULL", "WXR_VD_AZIM_RIGHT_PUSH",
        }, A350PanelLayout.NoFunctionControls.OrderBy(id => id, StringComparer.Ordinal));

        var controls = A350ControlMap.Load().Controls.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var rows = Placement.RowsByPanel.Values.SelectMany(r => r).ToList();
        foreach (string id in A350PanelLayout.NoFunctionControls)
        {
            Assert.True(controls.TryGetValue("AIRLINER_" + id, out var control), $"{id} is no control of the map");
            Assert.False(control!.Kind is A350Kinds.Cover or A350Kinds.None, $"{id} is no row by its kind already");
            Assert.False(A350PanelLayout.IsPlaced(control), id);
            Assert.DoesNotContain(rows, r => string.Equals(r.Control?.Id, control.Id, StringComparison.OrdinalIgnoreCase));
        }
        var panels = Placement.Structure.Values.SelectMany(p => p).ToList();
        Assert.DoesNotContain("Captain Individual Panel", panels);
        Assert.DoesNotContain("First Officer Individual Panel", panels);
        // The weather radar knobs' turns stay: only their push (auto) and pull (manual) write what nothing reads.
        Assert.Contains(rows, r => r.Key == "A350_WXR_ELEV_LEFT#INC");
        Assert.Contains(rows, r => r.Key == "A350_WXR_VD_AZIM_RIGHT#DEC");
    }

    /// <summary>[A350-45]: a control that moves a cockpit object or has its own sound is not one of those and keeps its row: a
    /// seat, a table, a sun shade, the HUD's cover and visor, the avionics bay hatch, the pen, the tablets, the printer's paper.</summary>
    [Theory]
    [InlineData("Captain Seat", "Captain seat forward (nudge)")]
    [InlineData("Observer Seat", "Jumpseat")]
    [InlineData("Tables", "Captain sliding table")]
    [InlineData("Tables", "First officer footrest")]
    [InlineData("Sun Shades", "Center sun shade")]
    [InlineData("Sun Shades", "First officer rear sun shade")]
    [InlineData("HUD", "Captain HUD cover")]
    [InlineData("HUD", "First officer HUD visor")]
    [InlineData("Doors and Hatches", "Avionics bay hatch")]
    [InlineData("Printer and Pen", "Pen")]
    [InlineData("Printer and Pen", "Torn paper put away")]
    [InlineData("EFB", "Captain EFB visibility")]
    [InlineData("EFB", "First officer EFB charging cable")]
    public void A_control_that_only_moves_a_cockpit_object_keeps_its_row(string panel, string name)
    {
        var row = Assert.Single(Placement.RowsByPanel[panel], r => r.Name == name);
        Assert.DoesNotContain(A350PanelLayout.Short(row.Control!.Id), A350PanelLayout.NoFunctionControls);
    }

    [Fact]
    public void Every_placed_control_has_a_panel_and_a_spoken_name()
    {
        foreach (var (panel, rows) in Placement.RowsByPanel)
        {
            Assert.False(string.IsNullOrWhiteSpace(panel));
            Assert.NotEmpty(rows);
            foreach (var row in rows)
            {
                Assert.False(string.IsNullOrWhiteSpace(row.Name), $"{panel}: {row.Key} has no name");
                // A name may equal the input event's short id where the cockpit's own word is that id ("ELT"), never a key or an id with underscores.
                Assert.True(row.Name != row.Key && row.Name != row.Control?.Id && row.Name != row.Control?.Key && !row.Name.Contains('_'),
                    $"{panel}: {row.Key} is spoken as its raw key");
            }
        }
    }

    [Fact]
    public void No_table_names_a_control_the_map_lacks()
    {
        var controls = A350ControlMap.Load().Controls;
        var shorts = controls.Select(c => A350PanelLayout.Short(c.Id)).ToHashSet(StringComparer.Ordinal);
        void Known(string table, IEnumerable<string> keys) =>
            Assert.True(!keys.Except(shorts).Any(), $"{table} names a control the map lacks: {string.Join(", ", keys.Except(shorts))}");
        Known(nameof(A350PanelLayout.NameOverrides), A350PanelLayout.NameOverrides.Keys);
        Known(nameof(A350PanelLayout.HiddenControls), A350PanelLayout.HiddenControls);
        Known(nameof(A350PanelLayout.ControlPanels), A350PanelLayout.ControlPanels.Keys);
        Known(nameof(A350PanelLayout.PositionOverrides), A350PanelLayout.PositionOverrides.Keys);
        Known(nameof(A350PanelLayout.MomentaryToggles), A350PanelLayout.MomentaryToggles);
        Known(nameof(A350PanelLayout.NoFunctionControls), A350PanelLayout.NoFunctionControls);
        Known(nameof(A350PanelLayout.TemperatureSelectors), A350PanelLayout.TemperatureSelectors.Keys);
        // The deferred table is keyed by panel.
        var panels = controls.Select(c => c.Panel).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(A350PanelLayout.DeferredPanels.Except(panels));
        // The ND's and the OIS switch's words are tables of position words: each is used by a control that exists.
        foreach (var words in new[] { A350PanelLayout.NdModes, A350PanelLayout.NdRanges, A350PanelLayout.OisSwitch })
            Assert.Contains(A350PanelLayout.PositionOverrides, e => ReferenceEquals(e.Value, words) && shorts.Contains(e.Key));
    }

    /// <summary>The two tablets on one panel, "EFB", after the tables ([A350-44], the owner, 2026-12-21; until then a panel a
    /// side): the captain's two rows, then the first officer's.</summary>
    [Fact]
    public void The_two_tablets_have_one_panel_after_the_tables()
    {
        var cockpit = Placement.Structure["Cockpit"];
        Assert.Equal(new[] { "Tables", "EFB", "Printer and Pen" }, cockpit.SkipWhile(p => p != "Tables").Take(3));
        var efb = Placement.RowsByPanel["EFB"];
        Assert.Equal(new[]
        {
            "Captain EFB visibility", "Captain EFB charging cable", "First officer EFB visibility", "First officer EFB charging cable",
        }, efb.Select(r => r.Name));
        Assert.Equal(new Dictionary<double, string> { [0] = "Shown", [1] = "Hidden" }, efb[0].Positions);
        Assert.Equal(new Dictionary<double, string> { [0] = "Disconnected", [1] = "Connected" }, efb[1].Positions);
        Assert.Equal(efb[0].Positions, efb[2].Positions);
        Assert.Equal(efb[1].Positions, efb[3].Positions);
    }

    /// <summary>Each HUD's cover, combiner and visor stand with its glareshield keys on the one "HUD" panel ([A350-44]; until
    /// 2026-12-21 on the Cockpit section's "HUD Unit" panels): the visor right after its side's cover and combiner.</summary>
    [Fact]
    public void Each_HUD_visor_sits_beside_its_sides_HUD_cover()
    {
        var hud = Placement.RowsByPanel["HUD"];
        Assert.Contains("HUD", Placement.Structure["Glareshield"]);
        Assert.Contains(hud, r => r.Name == "Captain HUD visor" && r.Positions[0] == "Shown" && r.Positions[1] == "Hidden");
        foreach (string side in new[] { "Captain", "First officer" })
        {
            int cover = hud.FindIndex(r => r.Name == side + " HUD cover");
            Assert.True(cover >= 0, side);
            Assert.Equal(new[] { side + " HUD cover", side + " HUD combiner", side + " HUD visor" }, hud.Skip(cover).Take(3).Select(r => r.Name));
        }
    }

    /// <summary>[A350-46] (the owner, 2026-12-21: a slider's bare 0 to 100 says no temperature): the four temperature selectors are
    /// lists of their eleven bands' words, the aircraft's own tooltip's, by the knob's value (0, 10 ... 100). The cabin's first
    /// position hands the cabin to the purser's panel.</summary>
    [Theory]
    [InlineData("Air", "A350_AIR_TEMP_COCKPIT", "Cockpit temperature",
        new[] { "18 C", "19.2 C", "20.4 C", "21.6 C", "22.8 C", "24 C", "25.2 C", "26.4 C", "27.6 C", "28.8 C", "30 C" })]
    [InlineData("Air", "A350_AIR_TEMP_CABIN", "Cabin temperature",
        new[] { "PURS SEL", "18 C", "19.3 C", "20.6 C", "21.9 C", "23.2 C", "24.5 C", "25.8 C", "27.1 C", "28.4 C", "30 C" })]
    [InlineData("Cargo Air", "A350_CARGO_AIR_COND_FWD_TEMP", "Forward temperature",
        new[] { "5 C", "7 C", "9 C", "11 C", "13 C", "15 C", "17 C", "19 C", "21 C", "23 C", "25 C" })]
    [InlineData("Cargo Air", "A350_CARGO_AIR_COND_BULK_TEMP", "Bulk temperature",
        new[] { "5 C", "7 C", "9 C", "11 C", "13 C", "15 C", "17 C", "19 C", "21 C", "23 C", "25 C" })]
    public void A_temperature_selector_is_a_list_of_its_eleven_bands(string panel, string key, string name, string[] words)
    {
        var row = Row(panel, key);
        Assert.Equal((name, A350RowAction.Set, A350Kinds.Knob), (row.Name, row.Action, row.Control!.Kind));
        Assert.Equal(11, words.Length);
        Assert.Equal(Enumerable.Range(0, 11).Select(i => i * 10.0), row.Positions.Keys.OrderBy(k => k));
        Assert.Equal(words, row.Positions.OrderBy(p => p.Key).Select(p => p.Value));
        Assert.Equal(row.Positions, A350PanelLayout.TemperatureSelectors[A350PanelLayout.Short(row.Control.Id)]);
    }

    /// <summary>[A350-46]: every other knob stays a slider, a row without position words (its panel label says its unit,
    /// A350PanelLabelTests).</summary>
    [Fact]
    public void Only_the_four_temperature_selectors_are_lists_among_the_knobs()
    {
        var lists = Placement.RowsByPanel.Values.SelectMany(r => r)
            .Where(r => r.Control?.Kind == A350Kinds.Knob && r.Positions.Count > 0).Select(r => r.Name);
        Assert.Equal(new[] { "Bulk temperature", "Cabin temperature", "Cockpit temperature", "Forward temperature" },
            lists.OrderBy(n => n, StringComparer.Ordinal));
    }

    /// <summary>[A350-46]: a knob the mouse left between two bands reads its band, the highest at or under it (the tooltip's own
    /// rule, <c>value 30 &gt;=</c>): 35 reads 30's "21.6 C". Under 0 reads the first band, over 100 the last.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(9.9, 0)]
    [InlineData(10, 10)]
    [InlineData(35, 30)]
    [InlineData(99.9, 90)]
    [InlineData(100, 100)]
    [InlineData(120, 100)]
    [InlineData(-5, 0)]
    public void A_knob_between_two_bands_reads_its_band(double knob, double band)
    {
        Assert.Equal(band, A350PanelLayout.TemperatureBand(knob));
        Assert.All(A350PanelLayout.TemperatureSelectors.Values, bands => Assert.Contains(A350PanelLayout.TemperatureBand(knob), bands.Keys));
    }

    [Fact]
    public void The_refuel_panels_eleven_controls_all_belong_to_the_Refuel_panel()
    {
        var refuel = A350ControlMap.Load().Controls.Where(c => c.Area == "A350_REFUEL_PANEL").ToList();
        Assert.Equal(11, refuel.Count);
        Assert.All(refuel, c => Assert.Equal("Refuel", A350PanelLayout.PanelFor(c)));
    }

    [Fact]
    public void The_six_display_power_keys_are_named_by_the_unit_they_power()
    {
        var names = Placement.RowsByPanel["Display Power"]   // one panel for the six ([A350-44])
            .ToDictionary(r => A350PanelLayout.Short(r.Control!.Id), r => r.Name);
        Assert.Equal(6, names.Count);
        Assert.Equal("Captain outer display", names["DISPLAY_OIS_LEFT_PWR"]);
        Assert.Equal("Captain inner display", names["DISPLAY_EFIS_LEFT_PWR"]);
        Assert.Equal("Center upper display", names["DISPLAY_SD_PWR"]);
        Assert.Equal("Center lower display", names["DISPLAY_PFDND_MFD_PWR"]);
        Assert.Equal("First officer inner display", names["DISPLAY_EFIS_RIGHT_PWR"]);
        Assert.Equal("First officer outer display", names["DISPLAY_OIS_RIGHT_PWR"]);
    }

    [Fact]
    public void No_overhead_panel_has_two_rows_with_one_name()
    {
        foreach (var panel in Placement.Structure["Overhead"])
        {
            var rows = Placement.RowsByPanel[panel];
            var dupes = rows.GroupBy(r => r.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(dupes.Count == 0, $"{panel}: {string.Join(", ", dupes)}");
        }
    }
}
