using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The pedestal's panels in the order the First Officer's flows touch them ([A350-44], the owner, 2026-12-21; the
/// A380's order until then), with the A380's words (ECAM keys, levers), the cockpit's own legends elsewhere, and positions
/// named from what the switch does where iniBuilds' tooltip names the click.</summary>
public class A350PedestalPanelTests
{
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());
    private const A350RowAction Set = A350RowAction.Set;
    private const A350RowAction Press = A350RowAction.Press;

    private static IEnumerable<(string Name, A350RowAction Action, string Positions)> Rows(string panel) =>
        Placement.RowsByPanel[panel].Select(r => (r.Name, r.Action,
            string.Join(", ", r.Positions.OrderBy(p => p.Key).Select(p =>
                $"{p.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)}={p.Value}"))));

    private static void AssertRows(string panel, params (string Name, A350RowAction Action, string Positions)[] expected) =>
        Assert.Equal(expected, Rows(panel));

    /// <summary>[A350-44] (the owner, 2026-12-21): the pedestal's panels as the First Officer's flows first touch them (the
    /// parking brake and flaps, the speed brake, the engines, the ECAM keys, the radar and transponder, the radios), then those
    /// no flow touches. One panel per cockpit panel: both pilots' ECAM keys, radar knobs and transfer keys stand on their
    /// panel's one app panel; only the three RMPs, each a unit of its own, keep a panel each. The "Cockpit" panel is gone: its
    /// lights are "Cockpit Lighting", its door switch has no row ([A350-45]).</summary>
    [Fact]
    public void The_pedestal_panels_follow_the_first_officers_flows()
    {
        Assert.Equal(new[]
        {
            "Flaps and Brakes", "Speed Brake", "Engines", "Thrust Levers", "ECAM Control Panel", "Trim", "Weather Radar", "Transponder",
            "Captain RMP", "Captain RMP audio", "First Officer RMP", "First Officer RMP audio", "RMP 3", "RMP 3 audio",
            "Display Transfer", "Cockpit Lighting", "Emergency Descent",
        }, Placement.Structure["Pedestal"]);
    }

    // Review 2026-10-29 (panels I1): the guard's tooltip words name the click ({0 OPEN, 1 CLOSE}, ACTION "OPEN GUARD"), as
    // the ELT guard's and the gravity gear cover's do, so the row read "Open" with the guard shut, and every EMER CANCEL
    // press (whose release writes 0 to the guard: it shuts) was announced "ECAM emergency cancel guard: Open".
    [Fact]
    public void The_emergency_cancel_guard_reads_closed_at_zero()
    {
        var guard = Placement.RowsByPanel.Values.SelectMany(r => r).Single(r => r.Name == "ECAM emergency cancel guard");
        Assert.Equal(new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }, guard.Positions);
    }

    [Fact]
    public void The_kccu_wheels_wait_for_the_kccu_panel()
    {
        Assert.DoesNotContain(Placement.RowsByPanel.Values.SelectMany(r => r), r => r.Control?.Panel is "FMGS_1" or "FMGS_2");
    }

    // The three RMPs (manual pp. 23, 74): each RMP's audio part (plan 28, D4) on a panel of its own, its microphone keys, volume
    // knobs and receptions (the knob pulled out), brightness, RAD NAV and INT/RAD, in the cockpit file's order, each RMP's twin
    // rows by their RMP first, as the EFIS panels' ("Captain LS"): Ctrl+M is one flat list, where three "VHF1 reception" rows
    // could not be told apart. iniBuilds names the VOICE key "VHF1" too: it is Voice. The keypad and page keys are no rows: the
    // RMP window presses them (A350RmpPanelsTests).
    [Theory]
    [InlineData("Captain RMP audio", 1, "Captain")]
    [InlineData("First Officer RMP audio", 2, "First officer")]
    [InlineData("RMP 3 audio", 3, "RMP 3")]
    public void Each_rmps_audio_panel_holds_its_own_controls(string panel, int n, string side)
    {
        var rows = Placement.RowsByPanel[panel];
        Assert.Equal(36, rows.Count);   // 25 keys and knobs and the 11 reception knobs' push-pull
        // The owner, 2026-11-21 ("Drop it"): no STBY RAD NAV row. The 1.2.8 cockpit has no key for it and nothing in it writes the
        // variable behind it, so a row for it did what no sighted pilot can do.
        Assert.DoesNotContain(rows, r => r.Name.Contains("STBY RAD NAV", StringComparison.Ordinal));
        Assert.All(rows, r => Assert.Matches($"_{n}(_BUTTON)?$", r.Control!.Id));
        Assert.Equal(rows.Count, rows.Select(r => r.Name).Distinct().Count());
        Assert.All(rows, r => Assert.StartsWith(side + " ", r.Name));
        var named = Rows(panel).ToList();
        foreach (var (name, action, positions) in new[]
        {
            ("VHF1 microphone", Press, ""), ("VHF1 volume", Set, ""),
            ("HF2 microphone", Press, ""), ("TEL2 volume", Set, ""), ("INT microphone", Press, ""), ("PA microphone", Press, ""),
            ("voice microphone", Press, ""), ("CAB volume", Set, ""), ("brightness", Set, ""),
            ("VHF1 reception", Set, "0=Off, 1=On"), ("voice reception", Set, "0=Off, 1=On"),
            ("RAD NAV", Set, "0=ADF 1, 1=ADF 2, 2=LS, 3=VOR 1, 4=VOR 2, 5=MKR"), ("INT/RAD", Set, "0=Radio, 1=Off, 2=Interphone"),
        })
            Assert.Contains((side + " " + name, action, positions), named);
    }

    [Fact]
    public void Engines()
    {
        // iniBuilds' master tooltip words are swapped (its OFF key reads ON): with both engines running the masters read 1.
        AssertRows("Engines",
            ("Engine mode selector", Set, "0=Crank, 1=Norm, 2=Ign start"),
            ("ENG 1 master", Set, "0=Off, 1=On"),
            ("ENG 2 master", Set, "0=Off, 1=On"));
    }

    [Fact]
    public void Thrust_levers()
    {
        const string detents = "-20=Reverse, -6=Reverse idle, 0=Idle, 12=50 percent N1, 25=Climb, 35=Flex/MCT, 45=TOGA";
        AssertRows("Thrust Levers",
            ("All thrust levers", Set, detents),
            ("Thrust lever 1", Set, detents),
            ("Left A/THR disconnect", Press, ""),
            ("Thrust lever 2", Set, detents),
            ("Right A/THR disconnect", Press, ""));
    }

    [Fact]
    public void Flaps_and_brakes()
    {
        // The cover's tooltip words are the click's action; the handle needs the cover and both guards open for DOWN.
        AssertRows("Flaps and Brakes",
            ("Flaps", Set, "0=Up, 1=1, 2=2, 3=3, 4=Full"),
            ("Parking brake", Set, "0=Off, 1=On"),
            ("Brake accumulator reinflate", Press, ""),
            ("Gravity gear extension cover", Set, "0=Closed, 1=Open"),
            ("Gravity gear extension guard 1", Set, "0=Closed, 1=Open"),
            ("Gravity gear extension guard 2", Set, "0=Closed, 1=Open"),
            ("Gravity gear extension", Set, "0=Reset, 1=Off, 2=Down"));
    }

    [Fact]
    public void Ecam_control_panel_takes_the_a380s_ecam_words()
    {
        var names = Rows("ECAM Control Panel").Select(r => r.Name).ToList();
        Assert.Equal(names.Distinct().Count(), names.Count);   // [VAR-1]
        foreach (var name in new[]
        {
            "ECAM ENG", "ECAM APU", "ECAM BLEED", "ECAM COND", "ECAM PRESS", "ECAM DOOR", "ECAM EL/AC", "ECAM EL/DC",
            "ECAM FUEL", "ECAM WHEEL", "ECAM HYD", "ECAM F/CTL", "ECAM all", "ECAM status", "ECAM video",
            "ECAM abnormal proc", "ECAM deferred proc", "ECAM dispatch", "ECAM more", "ECAM T.O config", "ECAM emergency cancel",
            "ECAM emergency cancel guard", "ECAM recall last", "ECAM recall all",
        })
            Assert.Contains(name, names);
    }

    /// <summary>Each pilot's ECP keys (CLEAR, CHECKLIST and the wheel at each end of the panel) at the end of the one "ECAM
    /// Control Panel" ([A350-44], the owner, 2026-12-21; a panel a side from 2026-10-27 until then): after the keys both
    /// pilots share, the captain's four, then the first officer's.</summary>
    [Fact]
    public void Each_pilots_ecam_keys_follow_the_shared_keys()
    {
        var rows = Rows("ECAM Control Panel").ToList();
        static (string, A350RowAction, string)[] Keys(string side) => new[]
        {
            ($"{side} ECAM checklist", Press, ""),
            ($"{side} ECAM wheel increase", A350RowAction.Increase, ""),
            ($"{side} ECAM wheel decrease", A350RowAction.Decrease, ""),
            ($"{side} ECAM clear", Press, ""),
        };
        Assert.Equal(Keys("Captain").Concat(Keys("First officer")), rows.TakeLast(8));
        Assert.Equal(("System display page", "ECAM WHEEL"), (rows[0].Name, rows[^9].Name));   // the shared keys' first and last
        Assert.DoesNotContain(rows.SkipLast(8), r => A350PanelLayout.SideRank(r.Name) != 0);
    }

    private const string EcamPanel = "ECAM Control Panel";

    /// <summary>The fourteen page keys, as their rows are labeled on the panel and in its order.</summary>
    private static readonly string[] PageKeys =
    {
        "APU", "BLEED", "COND", "DOOR", "EL/AC", "EL/DC", "ENG", "F/CTL", "FUEL", "HYD", "PRESS", "Status", "Video", "WHEEL",
    };

    /// <summary>[A350-49] (the owner, 2026-12-21: "One summary line"): the panel's status display listed its fourteen page
    /// keys' lights one by one, each a repeat of its key's own row, 23 lines in all. They are one line now, last among the
    /// lights and right above the SD page. The CLEAR keys' one light is one line too ([A350-50]): nine lines in all.</summary>
    [Fact]
    public void The_ecam_control_panels_status_display_names_its_page_keys_lights_on_one_line()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var lines = def.GetPanelDisplayVariables()[EcamPanel];
        Assert.Equal(new[]
        {
            "Abnormal proc light", "Deferred proc light", "Dispatch light", "Emergency cancel light", "More light",
            "Clear light", "SD knob light", "Page key lights", "System display page",
        }, lines.Select(k => vars[k].LabelInPanel));
        Assert.Equal(A350LightSummary.PageKeysKey, lines[^2]);
        Assert.Equal(IniBuildsA350Definition.SdPageKey, lines[^1]);
        var line = vars[A350LightSummary.PageKeysKey];
        Assert.Equal("ECAM page key lights", line.DisplayName);   // outside the panel its name says whose keys
        // Shown, never spoken and no Ctrl+M row.
        Assert.True(line.ExcludeFromMonitorManager && line.RenderAsReadOnlyStatus);
    }

    /// <summary>The fourteen lights stay variables: each key's row reads its own on its label. Only their lines are gone.</summary>
    [Fact]
    public void The_page_keys_lights_stay_variables_without_a_line()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var shown = def.GetPanelDisplayVariables().Values.SelectMany(keys => keys).ToHashSet(StringComparer.Ordinal);
        var lights = PageKeys.Select(k => $"ECAM {(k is "Status" or "Video" ? k.ToLowerInvariant() : k)} light")
            .Select(name => vars.Single(v => v.Value.DisplayName == name)).ToList();
        Assert.Equal(14, lights.Count);
        Assert.All(lights, light => Assert.StartsWith("A350_LT_ECAM_", light.Key));
        Assert.All(lights, light => Assert.DoesNotContain(light.Key, shown));
        // As before: never said and no Ctrl+M row, since they follow the SD page, which its own row speaks.
        Assert.All(lights, light => Assert.True(light.Value.ExcludeFromMonitorManager));
        // The line repaints with every light it names: the light's own inputs, its bus power and ANN LT.
        var repaint = vars[A350LightSummary.PageKeysKey].StateVariables!;
        Assert.All(lights, light => Assert.All(light.Value.StateVariables!, input => Assert.Contains(input, repaint)));
        // Each key's row repaints with its own light, which its label reads.
        foreach (var (word, light) in PageKeys.Zip(lights))
        {
            var row = def.GetPanelControls()[EcamPanel].Select(k => vars[k]).Single(v => v.LabelInPanel == word);
            Assert.All(light.Value.StateVariables!, input => Assert.Contains(input, row.StateVariables!));
        }
    }

    private static (IniBuildsA350Definition Def, Dictionary<string, double> Cache) Powered()
    {
        var cache = new Dictionary<string, double>(StringComparer.Ordinal);
        var def = new IniBuildsA350Definition { Cached = (_, key) => cache.TryGetValue(key, out var v) ? v : null };
        def.Attach(new SimConnectManager(IntPtr.Zero));
        cache[A350PanelLamps.AcPowerKey] = 1;
        cache[A350PanelLamps.DcPowerKey] = 1;
        cache[A350PanelLamps.AnnLtKey] = 1;   // BRT: 0 is TEST
        return (def, cache);
    }

    /// <summary>Sets a variable by name under every key that streams it (a light's first variable streams under its own key).</summary>
    private static void Deliver(IniBuildsA350Definition def, Dictionary<string, double> cache, string name, double value)
    {
        foreach (var (key, v) in def.GetVariables())
            if (string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
                cache[key] = value;
    }

    private static string PageKeyLights(IniBuildsA350Definition def, double carried = 0) =>
        def.TryGetDisplayOverride(A350LightSummary.PageKeysKey, carried, out var text) ? text : "(no override)";

    /// <summary>A page key is lit for the page the pilot chose (the page shown AND the pilot's choice) or for an advisory on
    /// its system, as the cockpit lights it; STS and VIDEO for their page while a pilot-chosen page shows.</summary>
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_page_key_line_names_the_lit_keys_in_the_panels_order(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var (def, cache) = Powered();
            Assert.Equal("--", PageKeyLights(def));   // nothing read yet
            Deliver(def, cache, "INI_ADVISORY_LIGHT", 0);
            Deliver(def, cache, "INI_ECAM_ACTIVE_PAGE", 5);
            Deliver(def, cache, "INI_ECAM_LIGHT", 1);
            Deliver(def, cache, "ECAM_CURRENT_STATUS", 1);
            Assert.Equal("BLEED", PageKeyLights(def));
            Deliver(def, cache, "INI_ADVISORY_LIGHT", 2);   // an advisory on the hydraulics beside the chosen page
            Assert.Equal("BLEED, HYD", PageKeyLights(def));
            Assert.Equal("BLEED, HYD", PageKeyLights(def, carried: 2));   // never the carrying variable's own value
            Deliver(def, cache, "INI_ECAM_LIGHT", 0);       // the page shows on its own: no key chosen
            Assert.Equal("HYD", PageKeyLights(def));
            Deliver(def, cache, "INI_ADVISORY_LIGHT", 0);
            Assert.Equal("none", PageKeyLights(def));

            Deliver(def, cache, "INI_ECAM_ACTIVE_PAGE", 14);
            Assert.Equal("Status", PageKeyLights(def));
            Deliver(def, cache, "INI_ECAM_ACTIVE_PAGE", 16);
            Assert.Equal("Video", PageKeyLights(def));
            Deliver(def, cache, "ECAM_CURRENT_STATUS", 0);
            Assert.Equal("none", PageKeyLights(def));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>The lights are the cockpit's: without the DC bus's light power none is lit, and ANN LT at TEST lights all
    /// fourteen, as a sighted pilot sees the panel.</summary>
    [Fact]
    public void The_page_key_line_follows_light_power_and_the_annunciator_test()
    {
        var (def, cache) = Powered();
        Deliver(def, cache, "INI_ADVISORY_LIGHT", 8);
        Deliver(def, cache, "INI_ECAM_ACTIVE_PAGE", 1);
        Deliver(def, cache, "INI_ECAM_LIGHT", 1);
        Deliver(def, cache, "ECAM_CURRENT_STATUS", 1);
        Assert.Equal("ENG, FUEL", PageKeyLights(def));
        cache[A350PanelLamps.DcPowerKey] = 0;
        Assert.Equal("none", PageKeyLights(def));
        cache[A350PanelLamps.DcPowerKey] = 1;
        cache[A350PanelLamps.AnnLtKey] = 0;   // TEST
        Assert.Equal(string.Join(", ", PageKeys), PageKeyLights(def));

        // Before the definition is attached to a sim there is nothing read at all.
        Assert.Equal("--", PageKeyLights(new IniBuildsA350Definition()));
    }

    /// <summary>The line's words are the page keys' own labels on the panel, in the rows' order.</summary>
    [Fact]
    public void The_page_key_lines_words_are_the_panels_rows()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var labels = def.GetPanelControls()[EcamPanel].Where(vars.ContainsKey).Select(k => vars[k].LabelInPanel);
        Assert.Equal(PageKeys, labels.Where(PageKeys.Contains));
    }

    /// <summary>Only the page keys' lights are summed up on the panel: a light that is the only reading of its state (ABN,
    /// DEFRD, DISPCH, MORE, the emergency cancel, CLEAR, the SD knob's) keeps its line; CLEAR's two lamps are one light and
    /// one line ([A350-50]). Over the whole
    /// cockpit: the three RMP audio panels' 66 lights ([A350-48]) and these 14, no other.</summary>
    [Fact]
    public void Only_the_page_keys_lights_are_summed_up_on_the_ecam_control_panel()
    {
        var lamps = A350PanelLamps.Resolve(A350ControlMap.Load(), Placement, IniBuildsA350Definition.CuratedSections).ToList();
        var ecam = lamps.Where(l => l.Panel == EcamPanel).ToList();
        var summed = ecam.Where(l => A350LightSummary.For(l) != null).ToList();
        Assert.Equal(PageKeys, summed.Select(l => A350LightSummary.For(l)!.Value.Word));
        Assert.All(summed, l => Assert.Equal(A350LightSummary.PageKeysKey, A350LightSummary.For(l)!.Value.Line.Key));
        Assert.Equal(new[]
        {
            "ECAM abnormal proc light", "ECAM deferred proc light", "ECAM dispatch light", "ECAM emergency cancel light",
            "ECAM more light", "Captain ECAM clear light", "First officer ECAM clear light", "SD knob light",
        }, ecam.Except(summed).Select(l => l.Name));
        Assert.Equal(80, lamps.Count(l => A350LightSummary.For(l) != null));
        Assert.Equal(7, lamps.Select(l => A350LightSummary.For(l)?.Line.Key).Where(k => k != null).Distinct().Count());
    }

    [Theory]
    [InlineData("ECAM BLEED light", "BLEED")]
    [InlineData("ECAM EL/AC light", "EL/AC")]
    [InlineData("ECAM F/CTL light", "F/CTL")]
    [InlineData("ECAM status light", "Status")]
    [InlineData("ECAM video light", "Video")]
    public void A_page_keys_light_is_named_as_its_keys_row(string light, string word) =>
        Assert.Equal(word, A350LightSummary.PageKey(light));

    /// <summary>The cockpit's surveillance panel as two app panels, the radar's and the transponder's, as on the A380. Both
    /// pilots' radar knobs on the one "Weather Radar" panel ([A350-44], the owner, 2026-12-21; a panel a side until then),
    /// after the two system keys both share. Each knob keeps its two turns; its push (AUTO MODE) and pull (MANUAL) have no
    /// row ([A350-45]): nothing in the sim follows them.</summary>
    [Fact]
    public void Weather_radar_and_transponder_split_the_surveillance_panel_as_the_a380()
    {
        var radar = Rows("Weather Radar").ToList();
        var expected = new List<(string, A350RowAction, string)>
        {
            ("Weather radar system 1", Press, ""), ("Weather radar system 2", Press, ""),
        };
        foreach (var side in new[] { "Captain", "First officer" })
            foreach (var knob in new[] { "elevation", "gain", "VD azimuth" })
            {
                expected.Add(($"{side} weather radar {knob} increase", A350RowAction.Increase, ""));
                expected.Add(($"{side} weather radar {knob} decrease", A350RowAction.Decrease, ""));
            }
        Assert.Equal(expected, radar);
        Assert.DoesNotContain(radar, r => r.Name.EndsWith(" auto", StringComparison.Ordinal) || r.Name.EndsWith(" manual", StringComparison.Ordinal));
        var xpdr = Rows("Transponder").Select(r => r.Name).ToList();
        Assert.Equal(new[] { "TAWS G/S mode", "TCAS above", "TCAS below", "TCAS TA only", "Transponder system 1", "Transponder system 2" },
            xpdr);   // the cockpit file's order
    }

    /// <summary>The pedestal's lighting panel ("Cockpit" until 2026-12-21, when it also held the door switch and the transfer
    /// keys): the three lights, the DU master and, from the Cockpit section's old "Misc", the dome light override. The door
    /// switch (LOCK, NORM, UNLOCK) has no row ([A350-45], the owner, 2026-12-21); the door itself is the Cockpit section's.</summary>
    [Fact]
    public void Cockpit_lighting()
    {
        AssertRows("Cockpit Lighting",
            ("Dome light", Set, ""), ("Flood light", Set, ""), ("Integral light", Set, ""),
            ("DU master brightness increase", A350RowAction.Increase, ""), ("DU master brightness decrease", A350RowAction.Decrease, ""),
            ("DU master", Set, "0=Inhibit, 1=On"),
            ("Dome light override", Set, "0=Off, 1=On"));
        // DU MASTER BRT steps every display through the WASM (INI_CKPT_LT_DU_MASTER_BRT_INC/_DEC, consumed live), but
        // nothing keeps INI_CKPT_LT_DU_MASTER_BRT, which its tooltip reads: no value line that would always read 0.
        var brt = A350ControlMap.Load().Find("AIRLINER_CKPT_LT_DU_MASTER_BRT")!;
        Assert.False(A350Readouts.HasValueLine(brt));
        Assert.DoesNotContain(Placement.RowsByPanel.Values.SelectMany(r => r), r => r.Name == "Cockpit door switch");
        Assert.DoesNotContain("Cockpit", Placement.RowsByPanel.Keys);
    }

    /// <summary>Both sides' OIS ON CTR and DISPLAY CYCLE (iniBuilds' OIS_DISPLAY_TRANSFER group) on the one "Display Transfer"
    /// panel, the captain's two first ([A350-44], the owner, 2026-12-21; a panel a side from 2026-10-27 until then), with
    /// their lights. 2.0.0: each is a momentary key (a press writes 1 to its own variable).</summary>
    [Fact]
    public void Display_transfer()
    {
        AssertRows("Display Transfer",
            ("Captain OIS on center", Press, ""), ("Captain display cycle", Press, ""),
            ("First officer OIS on center", Press, ""), ("First officer display cycle", Press, ""));
    }

    /// <summary>The transfer keys' lights, each by the cockpit's own legend (measured live 2026-12-18): OIS ON CENTER has two,
    /// INOP and ON (2.0.0 added ON); DISPLAY CYCLE has AVAIL. Each named for its pilot, the captain's three first.</summary>
    [Fact]
    public void Display_transfer_lights()
    {
        var map = A350ControlMap.Load();
        Assert.Equal(new[] { "Captain", "First officer" }.SelectMany(side => new[]
            {
                $"{side} OIS on center INOP light", $"{side} OIS on center on light", $"{side} display cycle available light",
            }),
            A350PanelLamps.Resolve(map, Placement, new[] { "Pedestal" }).Where(l => l.Panel == "Display Transfer").Select(l => l.Name));
    }
}

/// <summary>The pedestal's lights, named by what they show.</summary>
public class A350PedestalLightTests
{
    private static readonly A350ControlMap Map = A350ControlMap.Load();
    private static readonly A350Placement Placement = A350PanelLayout.Place(Map);
    private static readonly IReadOnlyList<A350Lamp> Lamps = A350PanelLamps.Resolve(Map, Placement, new[] { "Pedestal" });

    private static string Name(string node) => Lamps.Single(l => l.Key == "A350_LT_" + node).Name;

    [Fact]
    public void An_engine_masters_upper_legend_is_its_fire_light()
    {
        Assert.Equal("ENG 1 master fire light", Name("ENG_MASTER_1_SEQ1_LIGHT"));
        Assert.Equal("ENG 2 master fire light", Name("ENG_MASTER_2_SEQ1_LIGHT"));
        Assert.Equal("ENG 1 master fault light", Name("ENG_MASTER_1_SEQ2_LIGHT"));
    }

    [Fact]
    public void Each_light_reads_what_lights_it()
    {
        Assert.Equal("Captain OIS on center INOP light", Name("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT_SEQ1_LIGHT"));
        Assert.Equal("First officer OIS on center INOP light", Name("OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT_SEQ1_LIGHT"));
        Assert.Equal("Emergency descent armed light", Name("EMER_DESCENT_SEQ2_LIGHT"));   // INI_EMER_DES_ARMED_LIGHT
    }

    /// <summary>The pedestal door panel's OPEN and FAULT lights stay, though the panel's switch has no row ([A350-45], the
    /// owner, 2026-12-21): they stand beside the door's own rows on the Cockpit section's "Doors and Hatches", no longer among
    /// the pedestal's lights.</summary>
    [Fact]
    public void The_cockpit_doors_lights_stand_with_the_door()
    {
        var door = A350PanelLamps.Resolve(Map, Placement, new[] { "Cockpit" }).Where(l => l.Panel == "Doors and Hatches").ToList();
        Assert.Equal(new[]
        {
            ("A350_LT_CKPT_DOOR_LT_SEQ1_LIGHT", "Cockpit door open light"),       // INI_COCKPIT_DOOR above 0.01
            ("A350_LT_CKPT_DOOR_LT_SEQ2_LIGHT", "Cockpit door fault light"),
        }, door.Select(l => (l.Key, l.Name)));
        Assert.DoesNotContain(Lamps, l => l.Key.StartsWith("A350_LT_CKPT_DOOR_LT_", StringComparison.Ordinal));
    }
}
