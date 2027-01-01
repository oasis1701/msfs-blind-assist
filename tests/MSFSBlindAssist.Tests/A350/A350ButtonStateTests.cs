using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Every button row whose state the cockpit shows reads it on its label (the owner's rule, 2026-10-27): its
/// lit legends, or the state variable it switches.</summary>
public class A350ButtonStateTests
{
    private readonly Dictionary<string, double> _cache = new();
    private readonly IniBuildsA350Definition _def;

    public A350ButtonStateTests()
    {
        _def = new IniBuildsA350Definition();
        _def.Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null;
        _def.Attach(new SimConnectManager(IntPtr.Zero));
        _cache[Aircraft.A350.A350PanelLamps.AcPowerKey] = 1;
        _cache[Aircraft.A350.A350PanelLamps.DcPowerKey] = 1;
    }

    private string? State(string row) => _def.TryDescribeControlState(row, out var text) ? text : null;

    private void Lamps(params (string Key, double Value)[] lamps)
    {
        foreach (var (key, value) in lamps)
            _cache[key] = value;
    }

    /// <summary>Sets the variables the lights' rules read, by name, under every key that streams them (a light's first
    /// variable streams under the light's own key as well).</summary>
    private void Inputs(params (string Var, double Value)[] inputs)
    {
        foreach (var (name, value) in inputs)
            foreach (var (key, def) in _def.GetVariables())
                if (string.Equals(def.Name, name, StringComparison.OrdinalIgnoreCase))
                    _cache[key] = value;
    }

    [Fact]
    public void A_button_with_two_legends_names_the_lit_ones()
    {
        // EXT 1: AVAIL while the GPU is available and not online; ON while it is.
        Inputs(("INI_GPU_AVAIL", 1), ("INI_GEN_EXT_A_ONLINE", 0), ("INI_GPU1_SWITCH", 0));
        Assert.Equal("Available", State("A350_ELEC_EXT_1"));
        Inputs(("INI_GPU_AVAIL", 0));
        Assert.Equal("Off", State("A350_ELEC_EXT_1"));
        // APU AGENT, 2.0.0: SQUIB lights while the squib is armed (or the fire pushbutton is out, or the test) and the agent is
        // not yet discharged ((SQUIB or TEST or FIRE PB) and not DISCH); DISCH lights once it is. Both never light together.
        Inputs(("INI_APU_SQUIB", 1), ("INI_FIRE_TEST", 0), ("INI_FIRE_APU_FIRE_PB", 0), ("INI_FIRE_APU_AGENT_DISCH", 0));
        Assert.Equal("Squib", State("A350_FIRE_APU_AGENT"));
        Inputs(("INI_FIRE_APU_AGENT_DISCH", 1));
        Assert.Equal("Discharged", State("A350_FIRE_APU_AGENT"));
        Inputs(("INI_FIRE_TEST", 1));   // the fire test lights both legends: SQUIB yields to a discharged agent, so only DISCH
        Assert.Equal("Discharged", State("A350_FIRE_APU_AGENT"));
        Inputs(("INI_FIRE_APU_AGENT_DISCH", 0));
        Assert.Equal("Squib and discharged", State("A350_FIRE_APU_AGENT"));
    }

    // Live 2026-12-25: the APU's FIRE button, pressed for a fire, stayed out after it with its light off, and START did nothing.
    // The cockpit shows the button standing out; no light does.
    [Theory]
    [InlineData("A350_FIRE_ENG_1", "INI_FIRE_ENG_1_FIRE_PB")]
    [InlineData("A350_FIRE_ENG_2", "INI_FIRE_ENG_2_FIRE_PB")]
    [InlineData("A350_FIRE_APU", "INI_FIRE_APU_FIRE_PB")]
    public void A_fire_button_says_it_stands_out_beside_its_light(string row, string button)
    {
        var light = _def.GetVariables()["A350_LT_" + row["A350_".Length..] + "_LIGHT"];
        foreach (var input in light.StateVariables!)
            if (input != Aircraft.A350.A350PanelLamps.DcPowerKey && input != Aircraft.A350.A350PanelLamps.AcPowerKey)
                _cache[input] = 0;
        _cache[Aircraft.A350.A350PanelLamps.AnnLtKey] = 1;
        Assert.Null(State(row));   // the button's own variable is unread: nothing is said of it
        Inputs((button, 0));
        Assert.Equal("Off", State(row));
        Inputs((button, 1));
        Assert.Equal("Off, released", State(row));
        Inputs(("INI_FIRE_TEST", 1));
        Assert.Equal("On, released", State(row));
        Assert.Contains(_def.KeyForInput(button), _def.GetVariables()[row].StateVariables!);   // the label repaints with it
    }

    [Fact]
    public void A_master_light_reads_on_while_either_half_is_lit()
    {
        Lamps(("A350_LT_FCU_MASTER_CAUTION_LEFT_SEQ1_LIGHT", 0), ("A350_LT_FCU_MASTER_CAUTION_LEFT_SEQ2_LIGHT", 1));
        Assert.Equal("On", State("A350_FCU_MASTER_CAUTION_LEFT"));
    }

    [Fact]
    public void A_supply_buttons_lower_legend_is_its_shut_valve()
    {
        Lamps(("A350_LT_HYD_SUPPLY_ENG_1_GREEN_SEQ1_LIGHT", 0), ("A350_LT_HYD_SUPPLY_ENG_1_GREEN_SEQ2_LIGHT", 1));
        Assert.Equal("Shut", State("A350_HYD_SUPPLY_ENG_1_GREEN"));
    }

    [Theory]
    [InlineData("A350_FCU_SPD_MACH", "INI_AIRSPEED_IS_MACH", 1, "Mach")]
    [InlineData("A350_FCU_SPD_MACH", "INI_AIRSPEED_IS_MACH", 0, "Knots")]
    [InlineData("A350_FCU_TRK_FPA", "INI_TRACK_FPA_STATE", 1, "TRK-FPA")]
    [InlineData("A350_FCU_TRK_FPA", "INI_TRACK_FPA_STATE", 0, "HDG-V/S")]
    [InlineData("A350_EFIS_QNH_UNIT_SELECTOR_LEFT", "XMLVAR_Baro_Selector_HPA_1", 1, "Hectopascals")]
    [InlineData("A350_EFIS_QNH_UNIT_SELECTOR_RIGHT", "XMLVAR_Baro_Selector_HPA_2", 0, "Inches")]
    [InlineData("A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", "XMLVAR_Baro1_Mode", 3, "STD")]
    [InlineData("A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", "XMLVAR_Baro1_Mode", 0, "QNH")]
    // Live 2026-10-28: with INI_ALTITUDE_STATE 1 one knob click took 100 to 1000, with 0 it took 1000 to 1100. The
    // selector's own position is a local object variable; its press only sends INI_FCU_ALTITUDE_MODE_COMMAND.
    [InlineData("A350_FCU_ALT_SELECTOR", "INI_ALTITUDE_STATE", 1, "1000 feet")]
    [InlineData("A350_FCU_ALT_SELECTOR", "INI_ALTITUDE_STATE", 0, "100 feet")]
    public void A_button_with_a_state_variable_reads_it(string row, string var, double value, string expected)
    {
        _cache[_def.KeyForInput(var)] = value;
        Assert.Equal(expected, State(row));
        Assert.Contains(_def.KeyForInput(var), _def.GetVariables()[row].StateVariables!);   // the label repaints with it
    }

    // A navaid key lights for VOR and ADF alike (the cockpit XML's one legend): live 2026-10-30 the captain's VOR 1 key went
    // Off, VOR (INI_CPT_VOR1_ACTIVE 1), ADF (INI_CPT_ADF1_ACTIVE 1, the light still on), Off, with the ADF option fitted. Its
    // label says which, as the ND's needle labels do.
    [Theory]
    [InlineData("A350_EFIS_BSK_1_LEFT", "INI_CPT_VOR1_ACTIVE", "INI_CPT_ADF1_ACTIVE")]
    [InlineData("A350_EFIS_BSK_5_LEFT", "INI_CPT_VOR2_ACTIVE", "INI_CPT_ADF2_ACTIVE")]
    [InlineData("A350_EFIS_BSK_1_RIGHT", "INI_FO_VOR1_ACTIVE", "INI_FO_ADF1_ACTIVE")]
    [InlineData("A350_EFIS_BSK_5_RIGHT", "INI_FO_VOR2_ACTIVE", "INI_FO_ADF2_ACTIVE")]
    public void A_navaid_key_reads_vor_adf_or_off_where_its_light_cannot(string row, string vor, string adf)
    {
        Inputs((vor, 1), (adf, 0));
        Assert.Equal("VOR", State(row));
        Inputs((vor, 0), (adf, 1));
        Assert.Equal("ADF", State(row));
        Inputs((vor, 0), (adf, 0));
        Assert.Equal("Off", State(row));
        var repaint = _def.GetVariables()[row].StateVariables!;
        Assert.Contains(_def.KeyForInput(vor), repaint);
        Assert.Contains(_def.KeyForInput(adf), repaint);
    }

    // The heading knob reads managed while NAV is engaged (INI_ROLL_MODE 1, even with a heading preset in the window
    // during a NAV turn, dot 0) or armed (the window's managed dot, INI_FCU_HDG_DOT: on the ground before takeoff the
    // FCU shows dashes and the dot while no lateral mode is engaged yet, roll mode 0). Live 2026-10-28: on the stand
    // with NAV armed it read "Selected"; in flight a pull gave roll mode 2 and dot 0, a push roll mode 1 and dot 1.
    [Theory]
    [InlineData(1, 0, "Managed")]    // NAV engaged, a heading preset in the window
    [InlineData(1, 1, "Managed")]    // NAV engaged
    [InlineData(2, 0, "Selected")]   // HDG
    [InlineData(0, 1, "Managed")]    // on the ground, NAV armed
    [InlineData(0, 0, "Selected")]   // on the ground, a heading selected
    public void The_heading_knob_reads_nav_engaged_or_armed_as_managed(double rollMode, double dot, string expected)
    {
        _cache[_def.KeyForInput("INI_ROLL_MODE")] = rollMode;
        _cache[_def.KeyForInput("INI_FCU_HDG_DOT")] = dot;
        Assert.Equal(expected, _def.KnobMode("A350_FCU_HDG_KNOB_PUSH"));
        Assert.Equal(expected, _def.KnobMode("A350_FCU_HDG_KNOB_PULL"));
    }

    // The mode each knob changes, as its mode call-out says it ("Speed Mode: Managed"); V/S has no call-out.
    [Theory]
    [InlineData("A350_FCU_SPD_KNOB_PULL", "INI_MANAGED_SPEED", 1, "Managed")]
    [InlineData("A350_FCU_SPD_KNOB_PUSH", "INI_MANAGED_SPEED", 0, "Selected")]
    [InlineData("A350_FCU_ALT_KNOB_PUSH", "INI_FCU_ALT_DOT", 1, "Managed")]
    [InlineData("A350_FCU_VS_KNOB_PULL", "INI_PITCH_MODE", 8, "Engaged")]
    [InlineData("A350_FCU_VS_KNOB_PUSH", "INI_PITCH_MODE", 12, "Not engaged")]
    public void A_knob_reads_the_mode_it_changes(string row, string var, double value, string expected)
    {
        _cache[_def.KeyForInput(var)] = value;
        Assert.Equal(expected, _def.KnobMode(row));
    }

    // The owner, 2026-11-25: "Altitude knob push: selected" suggests the push selects; the output-mode keys say the mode. A knob's
    // push and pull rows keep their names and show no state; the mode call-out says the change.
    [Theory]
    [InlineData("A350_FCU_SPD_KNOB_PUSH")] [InlineData("A350_FCU_SPD_KNOB_PULL")]
    [InlineData("A350_FCU_HDG_KNOB_PUSH")] [InlineData("A350_FCU_HDG_KNOB_PULL")]
    [InlineData("A350_FCU_ALT_KNOB_PUSH")] [InlineData("A350_FCU_ALT_KNOB_PULL")]
    [InlineData("A350_FCU_VS_KNOB_PUSH")] [InlineData("A350_FCU_VS_KNOB_PULL")]
    public void A_knob_push_or_pull_shows_no_mode_on_its_label(string row)
    {
        foreach (var var in new[] { "INI_MANAGED_SPEED", "INI_ROLL_MODE", "INI_FCU_HDG_DOT", "INI_FCU_ALT_DOT", "INI_PITCH_MODE" })
            _cache[_def.KeyForInput(var)] = 1;
        Assert.Null(State(row));
        Assert.True(_def.GetVariables()[row].StateVariables is null or { Count: 0 });   // nothing repaints it
        Assert.NotNull(_def.KnobMode(row));
    }

    [Fact]
    public void A_momentary_button_with_nothing_to_show_reads_nothing()
    {
        Assert.Null(State("A350_CALLS_FWD"));
        Assert.Null(State("A350_FCU_CHRONO_LEFT"));
    }

    // A button the pilot presses and holds reads the cockpit's own record of it held: the L:var its Set writes while the
    // press value is 2 (A350WritePlan.HeldVarFor). Review 2026-10-28: a press row is never delivered (UpdateFrequency
    // Never), so a label composed from MSFSBA's belief never repainted after Space; this variable streams, and its
    // delivery repaints the label, after a flight reload too.
    [Theory]
    [InlineData("A350_FIRE_TEST", "INI_FIRE_TEST")]
    [InlineData("A350_ECAM_TO_CONFIG", "PUSH_ECAM_TOCONFIG")]
    [InlineData("A350_PARK_BRK_ACCU_REINFLATE", "INI_ACCU_REINFLATE")]
    // 1.2.8: each mask's PRESS TO TEST (the 1.2.7 keys kept) and its emergency knob's new push hold the flow blinker.
    [InlineData("A350_OXYTEST_CPT_PANEL", "INI_OXY_BLINKER_CPT")]
    [InlineData("A350_OXYTEST_FO_PANEL", "INI_OXY_BLINKER_FO")]
    [InlineData("A350_OXYTEST_TO_PANEL", "INI_OXY_BLINKER_1")]
    [InlineData("A350_OXYTEST_4TH_PANEL", "INI_OXY_BLINKER_2")]
    [InlineData("A350_OXY_CPT_KNOB_PUSH", "INI_OXY_BLINKER_CPT")]
    [InlineData("A350_OXY_FO_KNOB_PUSH", "INI_OXY_BLINKER_FO")]
    [InlineData("A350_OXY_1_KNOB_PUSH", "INI_OXY_BLINKER_1")]
    [InlineData("A350_OXY_2_KNOB_PUSH", "INI_OXY_BLINKER_2")]
    // (The CVR's TEST and ERASE were two more until 2026-12-21: they have no row, [A350-45].)
    [InlineData("A350_CALLS_MECH", "INI_CALLS_MECH")]
    [InlineData("A350_RMP_PA_CALL_1", "INI_RMP1_PA_CHANNEL")]
    [InlineData("A350_RMP_PA_CALL_2", "INI_RMP2_PA_CHANNEL")]
    [InlineData("A350_RMP_PA_CALL_3", "INI_RMP3_PA_CHANNEL")]
    public void A_held_button_reads_the_cockpit_s_record_of_it_held(string row, string heldVar)
    {
        string key = _def.KeyForInput(heldVar);
        Assert.Equal(UpdateFrequency.Continuous, _def.GetVariables()[key].UpdateFrequency);   // delivered
        Assert.Contains(key, _def.GetVariables()[row].StateVariables!);                      // and it repaints the label
        Inputs((heldVar, 1));
        Assert.StartsWith("Pressed", State(row));
        Inputs((heldVar, 0));
        Assert.StartsWith("Not pressed", State(row));
    }

    [Fact]
    public void A_held_button_reads_nothing_while_the_cockpit_s_record_is_unread() =>
        Assert.Null(State("A350_FIRE_TEST"));

    [Fact]
    public void A_held_PA_key_reads_its_microphone_light_too()
    {
        // Review 2026-10-28: the label said only Pressed, and the light's own change is quieted after the pilot's press
        // (its label says it), so the PA microphone light was on neither.
        var light = _def.GetVariables().Single(v => v.Value.DisplayName == "Captain PA microphone light");
        var repaint = _def.GetVariables()["A350_RMP_PA_CALL_1"].StateVariables!;
        Assert.All(light.Value.StateVariables!, input => Assert.Contains(input, repaint));   // the light repaints it too
        Inputs(("INI_RMP1_PA_CHANNEL", 1));
        Assert.Equal("Pressed, light on", State("A350_RMP_PA_CALL_1"));
        Inputs(("INI_RMP1_PA_CHANNEL", 0));
        Assert.Equal("Not pressed, light off", State("A350_RMP_PA_CALL_1"));
    }
}
