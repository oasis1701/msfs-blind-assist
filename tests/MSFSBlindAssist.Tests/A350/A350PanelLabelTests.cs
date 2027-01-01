using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// D5: a row on a side's own panel ("EFIS Captain", "Captain RMP") is labelled there without its side, as the panel already says
/// it; everywhere else (Ctrl+M, a background announcement, a window's or a hotkey's press) it keeps its full name ([VAR-1]).
/// On a panel both pilots work ("Warnings", "Wipers": [A350-44], the owner, 2026-12-21) every row keeps its full name there too:
/// the panel does not say whose it is. On a panel named for one unit ("ECAM Control Panel", "ISIS": [A350-47], the owner,
/// 2026-12-21) a label leaves that unit's word out and keeps its pilot. A slider row's label ends in its unit ([A350-46]).
/// </summary>
public class A350PanelLabelTests
{
    [Theory]
    [InlineData("EFIS Captain", "Captain ND mode", "ND mode")]
    [InlineData("First Officer Side Panel", "First officer OIS view offside", "OIS view offside")]
    [InlineData("Captain Seat", "Captain seat forward (nudge)", "Seat forward (nudge)")]
    [InlineData("RMP 3", "RMP 3 VHF1 reception", "VHF1 reception")]
    [InlineData("Captain Oxygen Mask", "Captain oxygen mask test", "Oxygen mask test")]
    [InlineData("First Officer Seat", "First officer shoulder harness", "Shoulder harness")]
    // The display lines are named after their panels, the first officer's with a capital O (final review M3).
    [InlineData("Captain PFD", "Captain PFD", "PFD")]
    [InlineData("First Officer PFD", "First Officer PFD", "PFD")]
    [InlineData("First Officer ND", "First Officer ND", "ND")]
    [InlineData("First Officer MFD", "First Officer MFD", "MFD")]
    [InlineData("First Officer HUD display", "First Officer HUD display", "HUD display")]
    public void A_sides_panel_drops_the_side(string panel, string name, string label) =>
        Assert.Equal(label, A350PanelLayout.PanelLabelFor(panel, name));

    [Fact]
    public void The_first_officers_display_panels_read_without_the_side()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        foreach (var (panel, label) in new[] { ("First Officer PFD", "PFD"), ("First Officer ND", "ND"), ("First Officer MFD", "MFD") })
            Assert.Contains(def.GetPanelDisplayVariables()[panel], k => vars[k].LabelInPanel == label);
    }

    [Theory]
    [InlineData("FCU", "AP 1")]
    // A panel both pilots work ([A350-44]): each row carries its pilot there too, or two rows of the panel would read alike.
    [InlineData("Warnings", "Captain master caution")]
    [InlineData("Wipers", "First officer wiper")]
    [InlineData("Tables", "Captain table")]
    [InlineData("Display Power", "Captain outer display")]
    // Not a panel named for one unit ([A350-47]): "ADIRS 1" would be "1", and two of the transponder's six rows carry its word.
    [InlineData("ADIRS", "ADIRS 1")]
    [InlineData("Transponder", "Transponder system 1")]
    public void A_shared_panels_rows_keep_their_names(string panel, string name) =>
        Assert.Null(A350PanelLayout.PanelLabelFor(panel, name));

    /// <summary>[A350-44]: in the definition, every row of a both-pilot panel but a slider is labeled by its full name; a slider's
    /// label is its full name and its unit ([A350-46]). The four both-pilot panels named for one unit drop that unit's word and
    /// keep the pilot: the test after the next.</summary>
    [Theory]
    [InlineData("Warnings")]
    [InlineData("Loudspeakers and Table Lights")]
    [InlineData("Wipers")]
    [InlineData("Display Power")]
    [InlineData("Display Transfer")]
    [InlineData("Sun Shades")]
    [InlineData("Sidesticks and Tillers")]
    [InlineData("Tables")]
    public void A_both_pilot_panels_rows_are_labeled_by_their_full_names(string panel)
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var rows = def.GetPanelControls()[panel].Where(vars.ContainsKey).Select(k => vars[k]).ToList();
        Assert.Contains(rows, v => v.DisplayName.StartsWith("Captain ", StringComparison.Ordinal));
        Assert.Contains(rows, v => v.DisplayName.StartsWith("First officer ", StringComparison.Ordinal));
        Assert.All(rows, v => Assert.Equal(v.RenderAsSlider ? v.DisplayName + " (percent)" : v.DisplayName, v.LabelInPanel));
    }

    /// <summary>[A350-47] (the owner, 2026-12-21): on a panel named for one unit, a name leaves that unit's word out. The word
    /// stands first ("ECAM BLEED") or right after the row's pilot, who stays ("Captain ECAM clear": the panel holds both
    /// pilots' rows); what is left starts in upper case when it starts the label. A light's and a status line's name alike.</summary>
    [Theory]
    [InlineData("ECAM Control Panel", "ECAM BLEED", "BLEED")]
    [InlineData("ECAM Control Panel", "ECAM all", "All")]
    [InlineData("ECAM Control Panel", "ECAM T.O config", "T.O config")]
    [InlineData("ECAM Control Panel", "ECAM emergency cancel guard", "Emergency cancel guard")]
    [InlineData("ECAM Control Panel", "Captain ECAM clear", "Captain clear")]
    [InlineData("ECAM Control Panel", "First officer ECAM wheel increase", "First officer wheel increase")]
    [InlineData("ECAM Control Panel", "ECAM BLEED light", "BLEED light")]
    [InlineData("ECAM Control Panel", "Captain ECAM clear light", "Captain clear light")]
    [InlineData("Weather Radar", "Weather radar system 1", "System 1")]
    [InlineData("Weather Radar", "Captain weather radar gain increase", "Captain gain increase")]
    [InlineData("Weather Radar", "First officer weather radar VD azimuth", "First officer VD azimuth")]
    [InlineData("HUD", "Captain HUD brightness", "Captain brightness")]
    [InlineData("HUD", "First officer HUD combiner", "First officer combiner")]
    [InlineData("SND", "SND STD/CHANGE", "STD/CHANGE")]
    [InlineData("SND", "SND set/sel knob increase", "Set/sel knob increase")]
    [InlineData("ISIS", "ISIS menu", "Menu")]
    [InlineData("ISIS", "ISIS QNH setting", "QNH setting")]
    [InlineData("EFB", "Captain EFB visibility", "Captain visibility")]
    [InlineData("EFB", "First officer EFB charging cable", "First officer charging cable")]
    [InlineData("Evacuation", "EVAC CAPT and PURS", "CAPT and PURS")]
    [InlineData("Evacuation", "EVAC horn off", "Horn off")]
    public void A_panel_named_for_one_unit_drops_the_units_word(string panel, string name, string label) =>
        Assert.Equal(label, A350PanelLayout.PanelLabelFor(panel, name));

    /// <summary>[A350-47]: a name keeps the word when it does not stand first or right after the pilot, when it is only part of
    /// a longer word, and when what is left would say nothing alone ("EVAC light" as "Light", "HUD option" as "Option").</summary>
    [Theory]
    [InlineData("ECAM Control Panel", "System display page")]
    [InlineData("ECAM Control Panel", "SD knob push")]
    [InlineData("SND", "Standby navigation display option")]
    [InlineData("Evacuation", "EVAC light")]
    [InlineData("HUD", "HUD option")]
    [InlineData("ISIS", "ISIS")]
    [InlineData("ISIS", "ISISX menu")]
    [InlineData("HUD", "Captain HUD")]
    [InlineData("HUD", "Brightness of the HUD glass")]
    public void A_unit_panels_name_without_the_word_in_its_place_or_left_bare_by_it_stays_whole(string panel, string name) =>
        Assert.Null(A350PanelLayout.PanelLabelFor(panel, name));

    /// <summary>The word is matched and the first letter raised by the invariant rules: under a Turkish Windows the PC's own
    /// rules hold "ISIS" and "isis" apart and raise "i" to a dotted capital.</summary>
    [Fact]
    public void A_shortened_label_is_the_same_under_a_turkish_windows()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("Inop", A350PanelLayout.PanelLabelFor("ISIS", "ISIS inop"));
            Assert.Equal("Minus", A350PanelLayout.PanelLabelFor("ISIS", "isis minus"));
            Assert.Equal("Identifier", A350PanelLayout.PanelLabelFor("EFIS Captain", "captain identifier"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }

    /// <summary>[A350-47]: the seven panels and no other, every row of each as it reads there, and each row's full name kept
    /// for everything said or listed outside the panel. A slider's unit follows the shortened name ([A350-46]).</summary>
    [Fact]
    public void The_seven_unit_panels_rows_read_without_their_units_word()
    {
        Assert.Equal(new[] { "ECAM Control Panel", "EFB", "Evacuation", "HUD", "ISIS", "SND", "Weather Radar" },
            A350PanelLayout.PanelWords.Keys.OrderBy(p => p, StringComparer.Ordinal));
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        string[] Labels(string panel) => def.GetPanelControls()[panel].Where(vars.ContainsKey).Select(k => vars[k].LabelInPanel).ToArray();

        Assert.Equal(new[]
        {
            "System display page", "SD knob push", "SD knob increase", "SD knob decrease", "Abnormal proc", "All", "APU", "BLEED",
            "COND", "Deferred proc", "Dispatch", "DOOR", "EL/AC", "EL/DC", "Emergency cancel", "Emergency cancel guard", "ENG",
            "F/CTL", "FUEL", "HYD", "More", "PRESS", "Recall all", "Recall last", "Status", "T.O config", "Video", "WHEEL",
            "Captain checklist", "Captain wheel increase", "Captain wheel decrease", "Captain clear", "First officer checklist",
            "First officer wheel increase", "First officer wheel decrease", "First officer clear",
        }, Labels("ECAM Control Panel"));
        Assert.Equal(new[]
        {
            "System 1", "System 2", "Captain elevation increase", "Captain elevation decrease", "Captain gain increase",
            "Captain gain decrease", "Captain VD azimuth increase", "Captain VD azimuth decrease", "First officer elevation increase",
            "First officer elevation decrease", "First officer gain increase", "First officer gain decrease",
            "First officer VD azimuth increase", "First officer VD azimuth decrease",
        }, Labels("Weather Radar"));
        Assert.Equal(new[]
        {
            "Captain brightness (percent)", "Captain crosswind mode", "Captain declutter", "Captain cover", "Captain combiner",
            "Captain visor", "First officer brightness (percent)", "First officer crosswind mode", "First officer declutter",
            "First officer cover", "First officer combiner", "First officer visor",
        }, Labels("HUD"));
        Assert.Equal(new[] { "STD/CHANGE", "LS/DIR TO", "Menu", "Minus", "Mode", "Plus", "Set/sel knob increase", "Set/sel knob decrease" },
            Labels("SND"));
        Assert.Equal(new[] { "STD/CHANGE", "LS/DIR TO", "Menu", "Minus", "Mode", "Plus", "QNH", "Set/sel knob increase", "Set/sel knob decrease" }, Labels("ISIS"));
        Assert.Equal(new[] { "Captain visibility", "Captain charging cable", "First officer visibility", "First officer charging cable" },
            Labels("EFB"));
        Assert.Equal(new[] { "Command", "Horn off", "CAPT and PURS" }, Labels("Evacuation"));

        // Outside its panel every one of them keeps its name with the unit's word: 82 rows.
        var shortened = A350PanelLayout.PanelWords.Keys.SelectMany(p => def.GetPanelControls()[p].Where(vars.ContainsKey).Select(k => vars[k]))
            .Where(v => v.PanelLabel != null && !(v.RenderAsSlider && v.PanelLabel == v.DisplayName + " (percent)")).ToList();
        Assert.Equal(82, shortened.Count);
        Assert.Contains(shortened, v => v.DisplayName == "ECAM BLEED" && v.LabelInPanel == "BLEED");
        Assert.Contains(shortened, v => v.DisplayName == "Captain HUD brightness" && v.LabelInPanel == "Captain brightness (percent)");
        Assert.Contains(shortened, v => v.DisplayName == "EVAC CAPT and PURS" && v.LabelInPanel == "CAPT and PURS");
    }

    /// <summary>[A350-47]: a unit panel's lights and status lines drop the word as its rows do, so a key and its light read
    /// alike ("Abnormal proc", "Abnormal proc light"); a name the word would leave bare stays whole.</summary>
    [Fact]
    public void A_unit_panels_lights_and_status_lines_read_without_the_units_word_too()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        string[] Lines(string panel) => def.GetPanelDisplayVariables()[panel].Where(vars.ContainsKey).Select(k => vars[k].LabelInPanel).ToArray();

        var ecam = Lines("ECAM Control Panel");
        Assert.Contains("Abnormal proc light", ecam);
        Assert.Contains("More light", ecam);
        Assert.Contains("Page key lights", ecam);   // the page keys' lights' one line ([A350-49])
        Assert.Contains("Clear light", ecam);   // one light for both pilots' keys: one line ([A350-50])
        Assert.Contains("System display page", ecam);
        Assert.DoesNotContain(ecam, l => l.Contains("ECAM", StringComparison.Ordinal));
        var radar = Lines("Weather Radar");
        Assert.Contains("Captain elevation", radar);
        Assert.Contains("First officer VD azimuth", radar);
        Assert.Contains("System 1 light", radar);
        Assert.DoesNotContain(radar, l => l.Contains("eather radar", StringComparison.Ordinal));
        Assert.Contains("QNH setting", Lines("ISIS"));
        Assert.Contains("EVAC light", Lines("Evacuation"));   // never "Light"
        Assert.Contains("HUD option", Lines("HUD"));           // never "Option"
        // Spoken, each keeps its word: a background announcement names the unit.
        Assert.Contains(vars.Values, v => v.DisplayName == "ECAM abnormal proc light" && v.PanelLabel == "Abnormal proc light");
        Assert.Contains(vars.Values, v => v.DisplayName == "ECAM page key lights" && v.PanelLabel == "Page key lights");
        Assert.Contains(vars.Values, v => v.DisplayName == "ISIS QNH setting" && v.PanelLabel == "QNH setting");
    }

    /// <summary>[A350-46] (the owner, 2026-12-21): a slider row says its unit in its panel label and nowhere else, so its
    /// announcements and Ctrl+M line stay as they were. On a pilot's own panel the side is dropped first ([A350-25]).</summary>
    [Fact]
    public void A_slider_row_says_percent_in_its_panel_label_only()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var sliders = def.GetPanelControls().SelectMany(p => p.Value.Where(vars.ContainsKey).Select(k => (Panel: p.Key, Var: vars[k])))
            .Where(r => r.Var.RenderAsSlider).ToList();
        Assert.NotEmpty(sliders);
        Assert.All(sliders, r =>
        {
            Assert.NotNull(r.Var.PanelLabel);
            Assert.EndsWith(" (percent)", r.Var.PanelLabel, StringComparison.Ordinal);
            Assert.DoesNotContain("(percent)", r.Var.DisplayName, StringComparison.Ordinal);
            // The label is the row's name on that panel (its full name, or without the side on a side's own panel) and the unit.
            Assert.Equal((A350PanelLayout.PanelLabelFor(r.Panel, r.Var.DisplayName) ?? r.Var.DisplayName) + " (percent)", r.Var.PanelLabel);
        });
        // No other variable carries the unit, on a panel or off it.
        Assert.DoesNotContain(vars.Values, v => !v.RenderAsSlider
            && (v.DisplayName.Contains("(percent)", StringComparison.Ordinal) || (v.PanelLabel?.Contains("(percent)", StringComparison.Ordinal) ?? false)));
        Assert.DoesNotContain(vars.Values, v => v.RenderAsSlider && v.PanelLabel == null);

        (string Label, string Name) Row(string panel, string name)
        {
            var v = def.GetPanelControls()[panel].Select(k => vars[k]).Single(x => x.DisplayName == name);
            return (v.LabelInPanel, v.DisplayName);
        }
        Assert.Equal(("Captain loudspeaker (percent)", "Captain loudspeaker"), Row("Loudspeakers and Table Lights", "Captain loudspeaker"));
        Assert.Equal(("Console light (percent)", "Captain console light"), Row("Captain Side Panel", "Captain console light"));
        Assert.Equal(("VHF1 volume (percent)", "First officer VHF1 volume"), Row("First Officer RMP audio", "First officer VHF1 volume"));
        Assert.Equal(("Dome light (percent)", "Dome light"), Row("Cockpit Lighting", "Dome light"));
    }

    /// <summary>[A350-25], [A350-44]: the captain's master caution and master warning lights are spoken without a side (their
    /// announcements and Ctrl+M: "Master caution"), and on the panel they share with the first officer's each is labeled by
    /// its own lamp's name, with its pilot, or "Master caution" and "First officer master caution light" would stand side
    /// by side: each pilot's master light reads that pilot's own variables, so both keep a line. Their spoken names stay
    /// sideless. A light both pilots' keys share is another matter, one line ([A350-50], the next test).</summary>
    [Fact]
    public void A_light_spoken_without_its_side_is_labeled_with_its_pilot_on_a_both_pilot_panel()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var lights = new[]
        {
            (Panel: "Warnings", Key: "A350_LT_FCU_MASTER_CAUTION_LEFT_SEQ1_LIGHT", Spoken: "Master caution", Label: "Captain master caution light"),
            (Panel: "Warnings", Key: "A350_LT_FCU_MASTER_WARNING_LEFT_SEQ1_LIGHT", Spoken: "Master warning", Label: "Captain master warning light"),
        };
        foreach (var light in lights)
        {
            Assert.Contains(light.Key, def.GetPanelDisplayVariables()[light.Panel]);
            Assert.Equal(light.Spoken, vars[light.Key].DisplayName);
            Assert.Equal(light.Label, vars[light.Key].PanelLabel);
            Assert.Equal(light.Label, vars[light.Key].LabelInPanel);
        }
        // Each first officer's twin is spoken with its side, so its name is its label already.
        var twin = vars["A350_LT_FCU_MASTER_CAUTION_RIGHT_SEQ1_LIGHT"];
        Assert.Equal(("First officer master caution light", (string?)null), (twin.DisplayName, twin.PanelLabel));
        // These two and no other line: a label that names a pilot its spoken name does not.
        var sided = def.GetPanelDisplayVariables().Concat(def.GetPanelControls()).SelectMany(p => p.Value).Distinct()
            .Where(k => vars.TryGetValue(k, out var v) && v.PanelLabel is { } label
                && A350PanelLayout.SideRank(label) != 0 && A350PanelLayout.SideRank(v.DisplayName) == 0);
        Assert.Equal(lights.Select(l => l.Key).OrderBy(k => k, StringComparer.Ordinal), sided.OrderBy(k => k, StringComparer.Ordinal));
    }

    /// <summary>[A350-50] (the owner, 2026-12-21: "One line each"): the autoland light, the ATC message light and the ECAM
    /// clear light are each ONE light, lit by one variable under both pilots' keys. The panel that holds both keys listed it
    /// twice, as the captain's and as the first officer's, two lines that always said the same. It is one line, where the
    /// captain's stood, named without a pilot as it is spoken (and without "ECAM" on that unit's panel, [A350-47]).</summary>
    [Fact]
    public void A_light_both_pilots_keys_share_is_one_line_named_without_a_pilot()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var shown = def.GetPanelDisplayVariables();
        var shared = new[]
        {
            (Panel: "Warnings", Key: "A350_LT_FCU_AUTO_LAND_LEFT_SEQ1_LIGHT", Twin: "A350_LT_FCU_AUTO_LAND_RIGHT_SEQ1_LIGHT",
                Spoken: "Autoland light", Label: "Autoland light", TwinRow: "First officer autoland"),
            (Panel: "Warnings", Key: "A350_LT_FCU_ATC_MSG_LEFT_SEQ1_LIGHT", Twin: "A350_LT_FCU_ATC_MSG_RIGHT_SEQ1_LIGHT",
                Spoken: "ATC message light", Label: "ATC message light", TwinRow: "First officer ATC message"),
            (Panel: "ECAM Control Panel", Key: "A350_LT_ECAM_CLEAR_LEFT_SEQ1_LIGHT", Twin: "A350_LT_ECAM_CLEAR_RIGHT_SEQ1_LIGHT",
                Spoken: "ECAM clear light", Label: "Clear light", TwinRow: "First officer ECAM clear"),
        };
        foreach (var light in shared)
        {
            Assert.Contains(light.Key, shown[light.Panel]);
            Assert.Equal(light.Spoken, vars[light.Key].DisplayName);
            Assert.Equal(light.Label, vars[light.Key].LabelInPanel);
            // The first officer's lamp has a line on no panel. It stays a variable: its key's row reads it on its label.
            Assert.All(shown, panel => Assert.DoesNotContain(light.Twin, panel.Value));
            var row = def.GetPanelControls()[light.Panel].Select(k => vars[k]).Single(v => v.DisplayName == light.TwinRow);
            Assert.All(vars[light.Twin].StateVariables!, input => Assert.Contains(input, row.StateVariables!));
            // As before: the one light speaks once, under the captain's lamp, and has one Ctrl+M row.
            Assert.False(vars[light.Key].ExcludeFromMonitorManager);
            Assert.True(vars[light.Twin].ExcludeFromMonitorManager);
        }
        // The Warnings panel's lights, as its status display lists them: each pilot's own master lights, the two shared
        // lights once where the captain's stood, then the sidestick priority lights.
        Assert.Equal(new[]
        {
            "Captain master caution light", "Captain master caution lower light", "Captain master warning light",
            "Autoland light", "ATC message light",
            "First officer master caution light", "First officer master caution lower light", "First officer master warning light",
            "Captain priority light", "Captain priority arrow light", "First officer priority light", "First officer priority arrow light",
        }, shown["Warnings"].Where(k => k.StartsWith("A350_LT_", StringComparison.Ordinal)).Select(k => vars[k].LabelInPanel));
    }

    /// <summary>[A350-50] over the whole cockpit: no status display lists one light as the captain's and again as the first
    /// officer's. Two lamps are one light when one rule lights both.</summary>
    [Fact]
    public void No_status_display_lists_one_light_for_each_pilot()
    {
        var def = new IniBuildsA350Definition();
        var lamps = A350PanelLamps.Resolve(A350ControlMap.Load(), A350PanelLayout.Place(A350ControlMap.Load()), IniBuildsA350Definition.CuratedSections)
            .ToDictionary(l => l.Key, StringComparer.Ordinal);
        var twice = def.GetPanelDisplayVariables()
            .SelectMany(panel => panel.Value.Where(lamps.ContainsKey).Select(k => lamps[k])
                .GroupBy(l => l.Rule.Source, StringComparer.Ordinal)
                .Where(g => g.Any(l => A350PanelLayout.SideRank(l.Name) == 1) && g.Any(l => A350PanelLayout.SideRank(l.Name) == 2))
                .Select(g => $"{panel.Key}: {string.Join(" / ", g.Select(l => l.Name))}"));
        Assert.Empty(twice);
    }

    [Fact]
    public void No_two_rows_of_a_panel_share_a_label()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        foreach (var (panel, keys) in def.GetPanelControls())
        {
            var labels = keys.Where(vars.ContainsKey).Select(k => vars[k].LabelInPanel).ToList();
            var twice = labels.GroupBy(l => l, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(twice.Count == 0, $"{panel}: two controls labelled {string.Join(", ", twice)}");
        }
        foreach (var (panel, keys) in def.GetPanelDisplayVariables())
        {
            var labels = keys.Where(vars.ContainsKey).Select(k => vars[k].LabelInPanel).ToList();
            var twice = labels.GroupBy(l => l, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(twice.Count == 0, $"{panel}: two status lines labelled {string.Join(", ", twice)}");
        }
    }

    [Fact]
    public void A_sides_panel_shows_its_rows_short_and_keeps_their_full_names()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var mode = def.GetPanelControls()["EFIS Captain"].Select(k => vars[k]).Single(v => v.DisplayName == "Captain ND mode");
        Assert.Equal("ND mode", mode.LabelInPanel);
        var ap1 = def.GetPanelControls()["FCU"].Select(k => vars[k]).Single(v => v.DisplayName == "AP 1");
        Assert.Null(ap1.PanelLabel);
    }

    [Fact]
    public void Ctrl_m_keeps_the_side()
    {
        var vars = new IniBuildsA350Definition().GetVariables();
        var rows = A350MonitorManagerForm.BuildRows(vars);
        // Every Ctrl+M row of a variable labeled short in its panel shows its full name (final review M10).
        var labeled = rows.Where(r => vars.TryGetValue(r.Key, out var v) && v.PanelLabel != null).ToList();
        Assert.NotEmpty(labeled);
        Assert.All(labeled, r => Assert.Equal(vars[r.Key].DisplayName, r.Label));
    }

    [Fact]
    public void A_panel_press_is_said_by_its_short_name_and_a_window_press_by_its_full_name()
    {
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
        };
        def.Attach(sim);
        // The captain's seat nudge, on "Captain Seat", a pilot's own panel: a press with no state to show. (The captain's chrono
        // until 2026-12-21, when its panel became the one "Warnings" panel of both pilots: the test below.)
        var nudge = def.GetPanelControls()["Captain Seat"].Select(k => (Key: k, Def: def.GetVariables()[k]))
            .Single(r => r.Def.DisplayName == "Captain seat forward (nudge)");
        Assert.Equal("Seat forward (nudge)", nudge.Def.LabelInPanel);

        def.HandleUIVariableSet(nudge.Key, 1, nudge.Def, sim, speech);   // the main window's panel
        Assert.Equal(A350PressOrigin.Panel, def.CurrentOrigin);
        Assert.True(def.PressRow(nudge.Key, sim, speech));                // a window's
        Assert.True(def.PressRow(nudge.Key, sim, speech, origin: A350PressOrigin.Hotkey));
        Assert.Equal(A350PressOrigin.Panel, def.CurrentOrigin);            // reset after each press

        Assert.Equal(new[] { "Seat forward (nudge) pressed", "Captain seat forward (nudge) pressed", "Captain seat forward (nudge) pressed" },
            speech.All);
    }

    /// <summary>[A350-44]: on a panel both pilots work the row's label is its full name, so a press from the panel is said with
    /// its pilot, as a window's and a hotkey's are: "Chrono pressed" on "Warnings" would not say whose.</summary>
    [Fact]
    public void A_press_on_a_both_pilot_panel_is_said_by_its_full_name_from_the_panel_too()
    {
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
        };
        def.Attach(sim);
        foreach (string name in new[] { "Captain chrono", "First officer chrono" })
        {
            var chrono = def.GetPanelControls()["Warnings"].Select(k => (Key: k, Def: def.GetVariables()[k]))
                .Single(r => r.Def.DisplayName == name);
            Assert.Null(chrono.Def.PanelLabel);
            def.HandleUIVariableSet(chrono.Key, 1, chrono.Def, sim, speech);   // the main window's panel
            Assert.True(def.PressRow(chrono.Key, sim, speech));                // a window's
        }
        Assert.Equal(new[] { "Captain chrono pressed", "Captain chrono pressed", "First officer chrono pressed", "First officer chrono pressed" },
            speech.All);
    }

    /// <summary>[A350-47]: a press from a unit's own panel is said by the label it has there ("Menu pressed" on "ISIS"); a
    /// window's and a hotkey's by its full name, which says the unit.</summary>
    [Fact]
    public void A_press_on_a_unit_panel_is_said_without_the_units_word_and_a_window_press_with_it()
    {
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
        };
        def.Attach(sim);
        var menu = def.GetPanelControls()["ISIS"].Select(k => (Key: k, Def: def.GetVariables()[k]))
            .Single(r => r.Def.DisplayName == "ISIS menu");
        Assert.Equal("Menu", menu.Def.LabelInPanel);
        def.HandleUIVariableSet(menu.Key, 1, menu.Def, sim, speech);   // the main window's panel
        Assert.True(def.PressRow(menu.Key, sim, speech));              // a window's
        Assert.True(def.PressRow(menu.Key, sim, speech, origin: A350PressOrigin.Hotkey));
        Assert.Equal(new[] { "Menu pressed", "ISIS menu pressed", "ISIS menu pressed" }, speech.All);
    }

    // Deferred 9: one voice per panel: "unavailable" and "did not move" take the press's name too, as "pressed" does.
    [Fact]
    public void Unavailable_is_said_by_the_name_its_press_had()
    {
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => false,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
        };
        def.Attach(sim);
        // A row of a pilot's own panel (the captain's chrono until its panel became both pilots' "Warnings", 2026-12-21).
        var nudge = def.GetPanelControls()["Captain Seat"].Select(k => (Key: k, Def: def.GetVariables()[k]))
            .Single(r => r.Def.DisplayName == "Captain seat forward (nudge)");
        def.HandleUIVariableSet(nudge.Key, 1, nudge.Def, sim, speech);
        def.PressRow(nudge.Key, sim, speech);
        Assert.Equal(new[] { "Seat forward (nudge) unavailable", "Captain seat forward (nudge) unavailable" }, speech.All);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Did_not_move_is_said_by_the_name_its_press_had(bool fromWindow)
    {
        var placement = A350PanelLayout.Place(A350ControlMap.Load());
        var (panel, row) = placement.RowsByPanel.SelectMany(p => p.Value.Select(r => (Panel: p.Key, Row: r)))
            .First(x => x.Row.Action == A350RowAction.Set && x.Row.Control?.Kind == A350Kinds.Toggle
                && A350Options.For(x.Row.Control.Id) == null && A350PanelLayout.PanelLabelFor(x.Panel, x.Row.Name) != null);
        var control = row.Control!;
        double off = control.StateForPosition(0), on = control.StateForPosition(1);
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            ReadFresh = (_, key, _) => Task.FromResult<double?>(key == row.Key ? off : null),
            Cached = (_, key) => key == row.Key ? off : null,
        };
        def.Attach(sim);
        if (fromWindow) def.PressRow(row.Key, sim, speech, on);
        else def.HandleUIVariableSet(row.Key, on, def.GetVariables()[row.Key], sim, speech);
        for (int i = 0; i < 100 && speech.All.Count == 0; i++) await Task.Delay(5);
        var variable = def.GetVariables()[row.Key];
        Assert.NotEqual(variable.DisplayName, variable.LabelInPanel);
        string name = fromWindow ? variable.DisplayName : variable.LabelInPanel;
        Assert.Single(speech.All);
        Assert.StartsWith(name + " did not move", speech.All[0], StringComparison.Ordinal);
    }

    // The step's value is said after the steps settle, when the press's origin is long gone: the name is the one its press had.
    // Since 2026-12-21 both pilots' radar knobs stand on the one "Weather Radar" panel ([A350-44]), where the value line's label
    // keeps its pilot and leaves out the panel's own words ([A350-47]): the panel's step reads back by that label, the window's by
    // the full name.
    [Theory]
    [InlineData(false, "Captain elevation: 3")]
    [InlineData(true, "Captain weather radar elevation: 3")]
    public void A_steps_read_back_is_said_by_the_name_its_press_had(bool fromWindow, string said)
    {
        long now = 100_000;
        var cache = new Dictionary<string, double>(StringComparer.Ordinal);
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            Clock = () => now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => cache.TryGetValue(key, out var v) ? v : null,
        };
        def.Attach(sim);
        var up = A350PanelLayout.Place(A350ControlMap.Load()).RowsByPanel.Values.SelectMany(r => r)
            .First(r => r.Control?.Id == "AIRLINER_WXR_ELEV_LEFT" && r.Action == A350RowAction.Increase);
        string valueKey = A350Readouts.KeyFor(up.Control!);
        cache[valueKey] = 1;
        if (fromWindow) def.PressRow(up.Key, sim, speech);
        else def.HandleUIVariableSet(up.Key, 1, def.GetVariables()[up.Key], sim, speech);
        cache[valueKey] = 3;
        def.ProcessSimVarUpdate(valueKey, 3, speech);
        now += A350FcuCallouts.StepSettleMs + 100;
        def.OnContinuousBatchDelivered(0);
        Assert.Equal(new[] { said }, speech.All);
    }

    [Fact]
    public void A_press_through_press_row_knows_its_origin_while_it_is_handled()
    {
        var seen = new List<A350PressOrigin>();
        var def = new OriginProbe(seen);
        var sim = new SimConnectManager(IntPtr.Zero);
        string key = def.GetPanelControls()["Warnings"].First();
        def.PressRow(key, sim, new SpeechCapture(), origin: A350PressOrigin.FirstOfficer);
        def.PressRow(key, sim, new SpeechCapture());
        def.HandleUIVariableSet(key, 1, def.GetVariables()[key], sim, new SpeechCapture());
        Assert.Equal(new[] { A350PressOrigin.FirstOfficer, A350PressOrigin.Window, A350PressOrigin.Panel }, seen);
    }

    [Fact]
    public void Press_row_is_false_for_no_row()
    {
        var def = new IniBuildsA350Definition();
        Assert.False(def.PressRow("A350_NO_SUCH_ROW", new SimConnectManager(IntPtr.Zero), new SpeechCapture()));
    }

    private sealed class OriginProbe : IniBuildsA350Definition
    {
        private readonly List<A350PressOrigin> _seen;
        public OriginProbe(List<A350PressOrigin> seen) => _seen = seen;

        internal override A350WriteOutcome WriteRow(string varKey, double value, SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
        {
            _seen.Add(CurrentOrigin);
            return A350WriteOutcome.Sent;
        }
    }
}
