using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// D4 (plan 28, task 7): each RMP is a tuning panel (a typed standby frequency and a swap for VHF 1 to 3) and an audio panel (the
/// microphone keys, volumes, receptions, brightness, RAD NAV, INT/RAD). The keypad and page keys are no rows: the RMP window presses
/// them. The tuning rows press the RMP's own keys (task 8, <see cref="A350RmpTuningTests"/>).
/// </summary>
public class A350RmpPanelsTests
{
    private static readonly A350ControlMap Map = A350ControlMap.Load();
    private static readonly A350Placement Placement = A350PanelLayout.Place(Map);

    /// <summary>The six RMP panels, each RMP's tuning panel before its audio panel. Since 2026-12-21 the three RMPs stand
    /// together, after the transponder as the First Officer's flows reach them ([A350-44], the owner; until then RMP 3's two
    /// closed the pedestal, in the A380's order). Each RMP is a unit of its own, so each keeps its panels: never one panel for
    /// the three. The pedestal's whole order is <c>A350PedestalPanelTests</c>'.</summary>
    [Fact]
    public void The_pedestal_holds_six_rmp_panels_in_order()
    {
        var pedestal = Placement.Structure["Pedestal"].ToList();
        var rmp = new[] { "Captain RMP", "Captain RMP audio", "First Officer RMP", "First Officer RMP audio", "RMP 3", "RMP 3 audio" };
        Assert.Equal(rmp, pedestal.Where(p => p.Contains("RMP", StringComparison.Ordinal)));
        int first = pedestal.IndexOf("Captain RMP");
        Assert.Equal(rmp, pedestal.Skip(first).Take(rmp.Length));
        Assert.Equal(("Transponder", "Display Transfer"), (pedestal[first - 1], pedestal[first + rmp.Length]));
    }

    [Theory]
    [InlineData(1, "Captain RMP", "Captain RMP audio", "Captain")]
    [InlineData(2, "First Officer RMP", "First Officer RMP audio", "First officer")]
    [InlineData(3, "RMP 3", "RMP 3 audio", "RMP 3")]
    public void Each_rmp_names_its_panels_and_side(int rmp, string tuning, string audio, string side)
    {
        Assert.Equal(tuning, A350RmpTuning.TuningPanel(rmp));
        Assert.Equal(audio, A350RmpTuning.AudioPanel(rmp));
        Assert.Equal(side, A350RmpTuning.Side(rmp));
    }

    [Fact]
    public void The_tuning_keys_parse_back()
    {
        Assert.Equal("A350_RMP2_VHF3_STBY_SET", A350RmpTuning.StandbyKey(2, 3));
        Assert.Equal("A350_RMP1_VHF2_SWAP", A350RmpTuning.SwapKey(1, 2));
        Assert.True(A350RmpTuning.TryParse("A350_RMP2_VHF3_STBY_SET", out int rmp, out int line, out bool swap));
        Assert.Equal((2, 3, false), (rmp, line, swap));
        Assert.True(A350RmpTuning.TryParse("A350_RMP3_VHF1_SWAP", out rmp, out line, out swap));
        Assert.Equal((3, 1, true), (rmp, line, swap));
        foreach (var key in new[] { "A350_RMP4_VHF1_SWAP", "A350_RMP1_VHF4_SWAP", "A350_RMP_LSK1_1", "A350_RMP1_VHF1_STBY", "", "A350_RMP1_VHF1_SWAPX" })
            Assert.False(A350RmpTuning.TryParse(key, out _, out _, out _), key);
    }

    [Theory]
    [InlineData(1, "Captain RMP", "Captain")]
    [InlineData(2, "First Officer RMP", "First officer")]
    [InlineData(3, "RMP 3", "RMP 3")]
    public void A_tuning_panel_is_three_fields_and_three_swaps(int rmp, string panel, string side)
    {
        var rows = Placement.RowsByPanel[panel];
        Assert.Equal(new[]
        {
            (A350RmpTuning.StandbyKey(rmp, 1), $"{side} VHF 1 standby frequency", A350RowAction.Typed),
            (A350RmpTuning.SwapKey(rmp, 1), $"{side} VHF 1 swap", A350RowAction.Press),
            (A350RmpTuning.StandbyKey(rmp, 2), $"{side} VHF 2 standby frequency", A350RowAction.Typed),
            (A350RmpTuning.SwapKey(rmp, 2), $"{side} VHF 2 swap", A350RowAction.Press),
            (A350RmpTuning.StandbyKey(rmp, 3), $"{side} VHF 3 standby frequency", A350RowAction.Typed),
            (A350RmpTuning.SwapKey(rmp, 3), $"{side} VHF 3 swap", A350RowAction.Press),
        }, rows.Select(r => (r.Key, r.Name, r.Action)));
        Assert.All(rows, r => Assert.Null(r.Control));
        Assert.All(rows, r => Assert.Empty(r.Positions));
        Assert.Equal(A350RmpTuning.Rows(rmp).Select(r => (r.Key, r.Name, r.Action)), rows.Select(r => (r.Key, r.Name, r.Action)));
    }

    // The controller's ruling: the audio panel keeps the cockpit file's order to its end (brightness, RAD NAV, INT/RAD).
    [Theory]
    [InlineData("Captain RMP audio", 1, "Captain")]
    [InlineData("First Officer RMP audio", 2, "First officer")]
    [InlineData("RMP 3 audio", 3, "RMP 3")]
    public void An_audio_panel_is_36_rows(string panel, int n, string side)
    {
        var rows = Placement.RowsByPanel[panel];
        Assert.Equal(36, rows.Count);   // 11 channels' microphone, reception and volume, then brightness, RAD NAV, INT/RAD
        Assert.All(rows, r => Assert.Matches($"^AIRLINER_RMP_.*_{n}(_BUTTON)?$", r.Control!.Id));
        Assert.Equal(new[] { "VHF1 microphone", "VHF1 reception", "VHF1 volume", "VHF2 microphone", "VHF2 reception", "VHF2 volume" }
            .Select(name => $"{side} {name}"), rows.Take(6).Select(r => r.Name));
        Assert.Equal(new[] { "brightness", "RAD NAV", "INT/RAD" }.Select(name => $"{side} {name}"), rows.TakeLast(3).Select(r => r.Name));
        Assert.Equal(33, rows.Count(r => r.Name.EndsWith(" microphone", StringComparison.Ordinal)
            || r.Name.EndsWith(" reception", StringComparison.Ordinal) || r.Name.EndsWith(" volume", StringComparison.Ordinal)));
    }

    [Fact]
    public void No_keypad_or_page_key_is_a_row()
    {
        var placed = Placement.RowsByPanel.Values.SelectMany(r => r).Where(r => r.Control != null).ToList();
        Assert.DoesNotContain(placed, r => A350PanelLayout.IsRmpScreenKey(A350PanelLayout.Short(r.Control!.Id)));
        // The keys it names: every digit, the point, clear, the arrows, LOAD, MSG CLR, the line and activation keys, the page keys.
        foreach (var key in new[] { "0", "9", "PERIOD", "CLR", "UP", "DOWN", "LOAD", "MSG_CLR", "LSK1", "LSK3", "ADK1", "ADK3",
                     "VHF", "HF", "TEL", "SQWK", "MENU", "NAV" })
            foreach (int n in new[] { 1, 2, 3 })
                Assert.True(A350PanelLayout.IsRmpScreenKey($"RMP_{key}_{n}"), key);
        foreach (var other in new[] { "RMP_VHF1_CALL_1", "RMP_VHF1_VOL_1", "RMP_VHF1_VOL_1_BUTTON", "RMP_BRT_2", "RMP_RAD_NAV_MODE_3",
                     "RMP_INT_RAD_1", "RMP_LSK4_1", "FCU_AP_1" })
            Assert.False(A350PanelLayout.IsRmpScreenKey(other), other);
        // The RMP window still presses them through the map's own controls.
        Assert.NotNull(Map.Find("AIRLINER_RMP_LSK1_1"));
    }

    [Fact]
    public void The_definition_offers_each_tuning_row()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        Assert.True(vars.ContainsKey(A350RmpTuning.StandbyKey(1, 1)));
        Assert.True(vars.ContainsKey(A350RmpTuning.SwapKey(3, 3)));
        // Every field the definition offers on the tuning panel is a "_SET" key, which the main window renders as a text field.
        Assert.All(def.GetPanelControls()["Captain RMP"].Where(k => !vars[k].RenderAsButton), k => Assert.EndsWith("_SET", k));
        Assert.Equal(3, def.GetPanelControls()["Captain RMP"].Count(k => !vars[k].RenderAsButton));
        Assert.False(vars[A350RmpTuning.StandbyKey(1, 1)].RenderAsButton);
        Assert.True(vars[A350RmpTuning.SwapKey(3, 3)].RenderAsButton);
        Assert.Equal(6, def.GetPanelControls()["Captain RMP"].Count);
        Assert.Equal(A350RmpTuning.Rows(1).Select(r => r.Key), def.GetPanelControls()["Captain RMP"]);
    }

    [Fact]
    public void The_load_light_and_the_off_lights_stay_on_the_tuning_panel()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var lines = def.GetPanelDisplayVariables()["Captain RMP"];
        Assert.Equal(new[]
        {
            "VHF 1 active frequency", "VHF 1 standby frequency", "VHF 2 active frequency", "VHF 2 standby frequency",
            "Captain load light", "Captain RMP off light", "Captain RMP off lower legend light",
        }, lines.Select(k => vars[k].DisplayName));
        Assert.Equal(A350RadioCallouts.ActiveKey(1), lines[0]);
        Assert.Equal("A350_LT_RMP_LOAD_1_SEQ1_LIGHT", lines[4]);
        // The audio panel's status display: its microphone keys' and volumes' lights, as two lines ([A350-48]).
        var audio = def.GetPanelDisplayVariables()["Captain RMP audio"].Select(k => vars[k].DisplayName).ToList();
        Assert.Equal(new[] { "Captain microphone", "Captain reception" }, audio);
        Assert.Equal("RMP 3 load light", vars[def.GetPanelDisplayVariables()["RMP 3"][4]].DisplayName);
    }

    private static readonly string[] Channels = { "VHF1", "VHF2", "VHF3", "HF1", "HF2", "TEL1", "TEL2", "INT", "PA", "Voice", "CAB" };

    /// <summary>[A350-48] (the owner, 2026-12-21): an audio panel's status display is two lines, where it listed its 22 lights
    /// one by one, each a repeat of what a row of the same panel says.</summary>
    [Theory]
    [InlineData(1, "Captain")]
    [InlineData(2, "First officer")]
    [InlineData(3, "RMP 3")]
    public void An_audio_panels_status_display_is_two_lines(int rmp, string side)
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var lines = def.GetPanelDisplayVariables()[A350RmpTuning.AudioPanel(rmp)];
        Assert.Equal(new[] { A350RmpAudioLights.MicrophoneKey(rmp), A350RmpAudioLights.ReceptionKey(rmp) }, lines);
        Assert.Equal(new[] { $"{side} microphone", $"{side} reception" }, lines.Select(k => vars[k].DisplayName));
        Assert.Equal(new[] { "Microphone", "Reception" }, lines.Select(k => vars[k].LabelInPanel));
        // Shown, never spoken and no Ctrl+M row: a light's own sentence is its light's.
        Assert.All(lines, k => Assert.True(vars[k].ExcludeFromMonitorManager && vars[k].RenderAsReadOnlyStatus));
    }

    /// <summary>The 22 lights stay: a microphone key's label reads its light, which is still said as it turns and keeps its
    /// Ctrl+M row; a volume knob's light mirrors its reception row, which speaks for it. Only their lines on the status
    /// display are gone.</summary>
    [Theory]
    [InlineData(1, "Captain")]
    [InlineData(2, "First officer")]
    [InlineData(3, "RMP 3")]
    public void An_audio_panels_lights_stay_variables_without_a_line(int rmp, string side)
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var shown = def.GetPanelDisplayVariables().Values.SelectMany(keys => keys).ToHashSet(StringComparer.Ordinal);
        foreach (var kind in new[] { "microphone light", "volume light" })
        {
            var lights = Channels.Select(c => $"{side} {(c == "Voice" ? "voice" : c)} {kind}")
                .Select(name => vars.Single(v => v.Value.DisplayName == name)).ToList();
            Assert.All(lights, light => Assert.DoesNotContain(light.Key, shown));
            Assert.All(lights, light => Assert.StartsWith("A350_LT_RMP_", light.Key));
            Assert.All(lights, light => Assert.Equal(kind == "volume light", light.Value.ExcludeFromMonitorManager));
            // Each line repaints with every light it names: the light's own inputs, its bus power and ANN LT.
            string line = kind == "microphone light" ? A350RmpAudioLights.MicrophoneKey(rmp) : A350RmpAudioLights.ReceptionKey(rmp);
            Assert.All(lights, light => Assert.All(light.Value.StateVariables!, input => Assert.Contains(input, vars[line].StateVariables!)));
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

    private static string Line(IniBuildsA350Definition def, string key, double carried = 0) =>
        def.TryGetDisplayOverride(key, carried, out var text) ? text : "(no override)";

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void An_audio_panels_lines_name_what_is_on_in_the_panels_order(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var (def, cache) = Powered();
            for (int channel = 1; channel <= 11; channel++)
                Deliver(def, cache, $"INI_RMP1_{channel}_RECEIVE_SEL", channel is 1 or 2 or 8 ? 1 : 0);
            Deliver(def, cache, "INI_RMP1_TRANSMIT_CHANNEL", 1);
            Deliver(def, cache, "INI_RMP1_PA_CHANNEL", 0);
            Assert.Equal("VHF1", Line(def, A350RmpAudioLights.MicrophoneKey(1)));
            Assert.Equal("VHF1, VHF2, INT", Line(def, A350RmpAudioLights.ReceptionKey(1)));

            // The voice key's light, and PA's, which is held beside whichever channel transmits: both lit, in the panel's order.
            Deliver(def, cache, "INI_RMP1_TRANSMIT_CHANNEL", 10);
            Deliver(def, cache, "INI_RMP1_PA_CHANNEL", 1);
            Assert.Equal("PA, Voice", Line(def, A350RmpAudioLights.MicrophoneKey(1)));

            // Never the carrying variable's own value: the line reads its lights, whatever value it is painted with.
            Assert.Equal("PA, Voice", Line(def, A350RmpAudioLights.MicrophoneKey(1), carried: 3));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void An_audio_panels_line_reads_none_with_no_light_lit()
    {
        var (def, cache) = Powered();
        for (int channel = 1; channel <= 11; channel++)
            Deliver(def, cache, $"INI_RMP2_{channel}_RECEIVE_SEL", 0);
        Deliver(def, cache, "INI_RMP2_TRANSMIT_CHANNEL", 0);
        Deliver(def, cache, "INI_RMP2_PA_CHANNEL", 0);
        Assert.Equal("none", Line(def, A350RmpAudioLights.MicrophoneKey(2)));
        Assert.Equal("none", Line(def, A350RmpAudioLights.ReceptionKey(2)));

        // A knob pushed in glows dim (the cockpit's 0.05) and is no light lit, as its own line read Off; pulled out it is.
        Deliver(def, cache, "INI_RMP2_3_RECEIVE_SEL", 1);
        Assert.Equal("VHF3", Line(def, A350RmpAudioLights.ReceptionKey(2)));
    }

    /// <summary>The lights are the cockpit's: without their bus's power none is lit, and ANN LT at TEST lights every one,
    /// as a sighted pilot sees the panel.</summary>
    [Fact]
    public void An_audio_panels_lines_follow_light_power_and_the_annunciator_test()
    {
        var (def, cache) = Powered();
        for (int channel = 1; channel <= 11; channel++)
            Deliver(def, cache, $"INI_RMP3_{channel}_RECEIVE_SEL", 1);
        Deliver(def, cache, "INI_RMP3_TRANSMIT_CHANNEL", 2);
        Deliver(def, cache, "INI_RMP3_PA_CHANNEL", 0);
        string all = string.Join(", ", Channels);
        Assert.Equal("VHF2", Line(def, A350RmpAudioLights.MicrophoneKey(3)));
        Assert.Equal(all, Line(def, A350RmpAudioLights.ReceptionKey(3)));

        cache[A350PanelLamps.AcPowerKey] = 0;   // the microphone keys' lights are on the AC bus, the volume knobs' on the DC
        Assert.Equal("none", Line(def, A350RmpAudioLights.MicrophoneKey(3)));
        Assert.Equal(all, Line(def, A350RmpAudioLights.ReceptionKey(3)));
        cache[A350PanelLamps.DcPowerKey] = 0;
        Assert.Equal("none", Line(def, A350RmpAudioLights.ReceptionKey(3)));

        cache[A350PanelLamps.AcPowerKey] = 1;
        cache[A350PanelLamps.AnnLtKey] = 0;   // TEST
        Assert.Equal(all, Line(def, A350RmpAudioLights.MicrophoneKey(3)));
    }

    /// <summary>While a light of the line is unread the line shows the status display's own mark for no value, never the
    /// lights read so far: half a panel read is not its state.</summary>
    [Fact]
    public void An_audio_panels_line_is_unread_until_every_light_is_read()
    {
        var (def, cache) = Powered();
        Assert.Equal("--", Line(def, A350RmpAudioLights.ReceptionKey(1)));
        for (int channel = 1; channel <= 10; channel++)
            Deliver(def, cache, $"INI_RMP1_{channel}_RECEIVE_SEL", 1);
        Assert.Equal("--", Line(def, A350RmpAudioLights.ReceptionKey(1)));
        Deliver(def, cache, "INI_RMP1_11_RECEIVE_SEL", 0);
        Assert.Equal("VHF1, VHF2, VHF3, HF1, HF2, TEL1, TEL2, INT, PA, Voice", Line(def, A350RmpAudioLights.ReceptionKey(1)));

        // Before the definition is attached to a sim there is nothing read at all.
        var unattached = new IniBuildsA350Definition();
        Assert.Equal("--", Line(unattached, A350RmpAudioLights.MicrophoneKey(1)));
    }

    [Theory]
    [InlineData("Captain VHF1 microphone light", "VHF1")]
    [InlineData("First officer voice volume light", "Voice")]
    [InlineData("RMP 3 CAB volume light", "CAB")]
    [InlineData("RMP 3 voice microphone light", "Voice")]
    [InlineData("Captain INT microphone light", "INT")]
    public void A_light_names_its_channel_as_its_rows_do(string light, string channel) =>
        Assert.Equal(channel, A350RmpAudioLights.Channel(light));

    /// <summary>Each line's channels are the words its panel's rows start with, in the rows' order.</summary>
    [Fact]
    public void The_lines_channels_are_the_panels_rows()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        var rows = def.GetPanelControls()["Captain RMP audio"].Select(k => vars[k].LabelInPanel)
            .Where(label => label.EndsWith(" microphone", StringComparison.Ordinal))
            .Select(label => label[..^" microphone".Length]);
        Assert.Equal(Channels, rows);
    }

    [Fact]
    public void Only_an_audio_panels_microphone_and_volume_lights_are_summed_up()
    {
        var lamps = A350PanelLamps.Resolve(Map, Placement, IniBuildsA350Definition.CuratedSections).ToList();
        var summed = lamps.Where(l => A350RmpAudioLights.LineFor(l) != null).ToList();
        Assert.Equal(66, summed.Count);   // 22 a panel
        Assert.All(summed, l => Assert.EndsWith(" audio", l.Panel));
        Assert.Equal(6, summed.Select(l => A350RmpAudioLights.LineFor(l)!.Key).Distinct().Count());
        // No other light sits on an audio panel, and a tuning panel's lights keep their lines.
        Assert.Empty(lamps.Where(l => l.Panel.EndsWith(" audio", StringComparison.Ordinal)).Except(summed));
        Assert.Contains(lamps, l => l.Panel == "Captain RMP" && A350RmpAudioLights.LineFor(l) == null);
    }

    [Fact]
    public void Compose_names_the_lit_lights_or_none_or_unread()
    {
        Assert.Equal("none", A350LightSummary.Compose(Array.Empty<(string, bool?)>()));
        Assert.Equal("none", A350LightSummary.Compose(new (string, bool?)[] { ("VHF1", false), ("INT", false) }));
        Assert.Equal("INT", A350LightSummary.Compose(new (string, bool?)[] { ("VHF1", false), ("INT", true) }));
        Assert.Equal("VHF1, INT", A350LightSummary.Compose(new (string, bool?)[] { ("VHF1", true), ("VHF2", false), ("INT", true) }));
        Assert.Equal("--", A350LightSummary.Compose(new (string, bool?)[] { ("VHF1", true), ("VHF2", null) }));
    }

    [Fact]
    public void Every_rmp_row_has_a_short_label()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        foreach (int rmp in new[] { 1, 2, 3 })
            foreach (var panel in new[] { A350RmpTuning.TuningPanel(rmp), A350RmpTuning.AudioPanel(rmp) })
                Assert.All(def.GetPanelControls()[panel], k => Assert.NotNull(vars[k].PanelLabel));
        string Label(string panel, string name) =>
            def.GetPanelControls()[panel].Select(k => vars[k]).Single(v => v.DisplayName == name).LabelInPanel;
        Assert.Equal("VHF 1 swap", Label("Captain RMP", "Captain VHF 1 swap"));
        Assert.Equal("VHF 2 standby frequency", Label("First Officer RMP", "First officer VHF 2 standby frequency"));
        Assert.Equal("VHF1 reception", Label("Captain RMP audio", "Captain VHF1 reception"));
        Assert.Equal("INT/RAD", Label("RMP 3 audio", "RMP 3 INT/RAD"));
    }

    [Theory]
    [InlineData(1, 1, false, 121.9)]
    [InlineData(3, 3, true, 1)]
    public void A_tuning_row_is_claimed_and_presses_its_own_rmp(int rmp, int line, bool swap, double value)
    {
        var speech = new SpeechCapture();
        var sent = new List<string>();
        var sim = new SimConnectManager(IntPtr.Zero);
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, rpn) => sent.Add(rpn),
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
        };
        def.Attach(sim);
        string key = swap ? A350RmpTuning.SwapKey(rmp, line) : A350RmpTuning.StandbyKey(rmp, line);
        Assert.True(def.HandleUIVariableSet(key, value, def.GetVariables()[key], sim, speech));   // claimed: never MainForm's generic write
        Assert.Empty(speech.All);   // the read-back comes once the keys are pressed
        Assert.Equal(A350Rmp.Press(rmp, "VHF"), Assert.Single(sent));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void A_frequency_line_reads_in_megahertz_whatever_the_culture(string culture)
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var def = new IniBuildsA350Definition();
            Assert.True(def.TryGetDisplayOverride(A350RadioCallouts.ActiveKey(1), 121.9, out var active));
            Assert.Equal("121.900", active);
            Assert.True(def.TryGetDisplayOverride(A350RadioCallouts.StandbyKey(2), 124.85, out var standby));
            Assert.Equal("124.850", standby);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }
}
