using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// 2.0.0: the ADR and IR keys, the four display power keys, the two OIS display power keys and the four OIS transfer keys are
/// momentary keys (a press writes 1; no state variable of their own). An ADR or IR key reads the latched state the aircraft still
/// keeps (<c>INI_ADR&lt;n&gt;_BUTTON</c>, <c>INI_IR&lt;n&gt;_STATE</c>) and its FAULT light; a key with no light of its own state says
/// "&lt;name&gt; pressed" once.
/// </summary>
public class A350MomentaryRowsTests
{
    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly List<string> _sent = new();
    private readonly IniBuildsA350Definition _def;
    private readonly SimConnectManager _sim = new(IntPtr.Zero);

    public A350MomentaryRowsTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, rpn) => _sent.Add(rpn),
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = _ => false,
            ActiveBatches = _ => new[] { 0 },
        };
        _def.Attach(_sim);
        _cache[A350PanelLamps.AcPowerKey] = 1;
        _cache[A350PanelLamps.DcPowerKey] = 1;
        _cache[A350PanelLamps.AnnLtKey] = 1;   // BRT, not TEST
    }

    private string? State(string row) => _def.TryDescribeControlState(row, out var text) ? text : null;

    /// <summary>Sets a variable the lights' rules or a key's state read, by name, under the key that streams it.</summary>
    private void Set(string name, double value) => _cache[_def.KeyForInput(name)] = value;

    private void Press(string row) => _def.HandleUIVariableSet(row, 1, _def.GetVariables()[row], _sim, _speech);

    private void BatchAfter(int ms)
    {
        _now += ms;
        _def.OnContinuousBatchDelivered(0);
    }

    /// <summary>Delivers a variable's value as the stream does: into the cache, then through the definition.</summary>
    private void Deliver(string name, double value)
    {
        string key = _def.KeyForInput(name);
        _cache[key] = value;
        _def.ProcessSimVarUpdate(key, value, _speech);
    }

    // ---- ADR and IR: On and Off from the key's variable, Fault from its FAULT light ----

    /// <summary>The ADIRS mode selector's state (<c>INI_IRS&lt;n&gt;_STATE</c>, 0 off), under the key the OFF lights read it by.</summary>
    private void Mode(int n, double value) => _cache[A350PanelLamps.InputKey($"INI_IRS{n}_STATE")] = value;

    private void ReadsOnOffAndFault(string row, string stateVar, string faultVar, int n)
    {
        Mode(n, 0);   // the ADIRS mode selector OFF: the key's OFF light is dark whatever the key's state
        Set(faultVar, 0);
        Set(stateVar, 1);
        Assert.Equal("On", State(row));
        Set(stateVar, 0);
        Assert.Equal("Off", State(row));   // read from the variable, not from the dark OFF light
        Set(stateVar, 1);
        Set(faultVar, 1);
        Assert.Equal("Fault", State(row));
        Set(stateVar, 0);
        Assert.Equal("Fault and off", State(row));
        // The mode selector at NAV lights the OFF light of an off key: the same words.
        Mode(n, 1);
        Set(faultVar, 0);
        Assert.Equal("Off", State(row));
        // The FAULT light is read as every light is: with its bus, and ANN LT at TEST lights it.
        Set(stateVar, 1);
        _cache[A350PanelLamps.AcPowerKey] = 0;
        Set(faultVar, 1);
        Assert.Equal("On", State(row));
        _cache[A350PanelLamps.AcPowerKey] = 1;
        Set(faultVar, 0);
        _cache[A350PanelLamps.AnnLtKey] = 0;
        Assert.Equal("Fault", State(row));
        _cache[A350PanelLamps.AnnLtKey] = 1;
        // The label repaints with the variable and the FAULT light.
        var repaint = _def.GetVariables()[row].StateVariables!;
        Assert.Contains(_def.KeyForInput(stateVar), repaint);
        Assert.Contains(_def.KeyForInput(faultVar), repaint);
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void An_ir_reads_on_off_and_fault_from_its_lamps(int n) =>
        ReadsOnOffAndFault($"A350_IRS_IR_{n}", $"INI_IR{n}_STATE", $"INI_IR{n}_FAULT", n);

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void An_adr_reads_on_off_and_fault_from_its_lamps(int n) =>
        ReadsOnOffAndFault($"A350_IRS_ADR_{n}", $"INI_ADR{n}_BUTTON", $"INI_ADR{n}_FAULT", n);

    [Fact]
    public void An_adirs_key_reads_nothing_while_its_state_or_its_fault_light_is_unread()
    {
        Assert.Null(State("A350_IRS_IR_1"));
        Set("INI_IR1_STATE", 1);
        Assert.Null(State("A350_IRS_IR_1"));   // the FAULT light is still unread
        Set("INI_IR1_FAULT", 0);
        Assert.Equal("On", State("A350_IRS_IR_1"));
    }

    // The display keys' press time (A350UnitChangeCallout's own-press silence) is noted where every press row passes.
    [Fact]
    public void A_display_keys_press_through_the_row_path_is_noted_and_another_is_not()
    {
        Assert.Null(_def.DisplayKeyPress.Last);
        Press("A350_IRS_IR_1");
        Assert.Null(_def.DisplayKeyPress.Last);
        var before = DateTime.UtcNow;
        Press("A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT");
        Assert.InRange(_def.DisplayKeyPress.Last!.Value, before, DateTime.UtcNow);
        _def.DisplayKeyPress.Reset();
        Press("A350_DISPLAY_EFIS_LEFT_PWR");
        Assert.NotNull(_def.DisplayKeyPress.Last);
    }

    [Fact]
    public void The_irs_status_line_reads_the_lamp_state()
    {
        // The alignment line sits beside the IR key on the ADIRS panel, and the key beside it reads the same IR's state: both from
        // the variables the aircraft still keeps, never from the key's own (it has none).
        var displays = _def.GetPanelDisplayVariables();
        var panel = displays.Single(p => p.Value.Contains("A350_STAT_IR1_ALIGNED"));
        Assert.Equal("ADIRS", panel.Key);
        Assert.True(_def.TryGetDisplayOverride("A350_STAT_IR1_ALIGNED", 1, out var aligned));
        Assert.Equal("Aligned", aligned);
        Assert.Null(_def.GetVariables()["A350_IRS_IR_1"].StateVariable);
        Set("INI_IR1_STATE", 1);
        Set("INI_IR1_FAULT", 0);
        Assert.Equal("On", State("A350_IRS_IR_1"));
    }

    // ---- an IR going off ----

    [Fact]
    public void An_ir_going_off_is_announced_once()
    {
        Set("INI_IR1_FAULT", 0);
        // The OFF light's inputs as the stream delivers them: the mode selector at NAV, the buses, ANN LT at BRT, and the key's
        // state (the light's first input) on: the baseline, the light dark.
        foreach (var key in new[] { A350PanelLamps.InputKey("INI_IRS1_STATE"), A350PanelLamps.AcPowerKey, A350PanelLamps.AnnLtKey })
            _def.ProcessSimVarUpdate(key, 1, _speech);
        Mode(1, 1);
        Deliver("INI_IR1_STATE", 1);
        BatchAfter(1000);
        BatchAfter(MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);   // the deliveries after a load settle: lights speak from here
        Assert.Empty(_speech.All);

        // The pilot's press: the aircraft takes it on a later frame, so the state and its OFF light move after the press. The label
        // says the new state ("Off", repainted with the variable); nothing else speaks, neither a "pressed" nor the OFF light.
        Press("A350_IRS_IR_1");
        Assert.Empty(_speech.All);
        BatchAfter(900);
        Deliver("INI_IR1_STATE", 0);
        BatchAfter(A350LampSpeech.GatherMs + 100);
        Assert.Equal("Off", State("A350_IRS_IR_1"));
        Assert.Empty(_speech.All);

        // Back on, then off by something else, once the press's window has passed: the OFF light says it, once.
        _now += IniBuildsA350Definition.PressedLampMs + 100;
        Deliver("INI_IR1_STATE", 1);
        BatchAfter(A350LampSpeech.OffHoldMs + 100);
        _speech.All.Clear();
        Deliver("INI_IR1_STATE", 0);
        BatchAfter(A350LampSpeech.GatherMs + 100);
        Assert.Equal(new[] { "IR 1 off light on" }, _speech.All);
    }

    // ---- the display power keys say "pressed" ----

    [Theory]
    [InlineData("A350_DISPLAY_OIS_LEFT_PWR")] [InlineData("A350_DISPLAY_OIS_RIGHT_PWR")]
    [InlineData("A350_DISPLAY_EFIS_LEFT_PWR")] [InlineData("A350_DISPLAY_EFIS_RIGHT_PWR")]
    [InlineData("A350_DISPLAY_PFDND_MFD_PWR")] [InlineData("A350_DISPLAY_SD_PWR")]
    public void A_display_power_key_says_pressed_once(string row)
    {
        // Its only light is the panel's integral lighting, which says nothing of the key: it has no state to read.
        Set("INI_CKPT_LT_INTEG", 1);
        Assert.Null(State(row));
        Assert.True(_def.GetVariables()[row].StateVariables is null or { Count: 0 });
        Press(row);
        Assert.Equal(new[] { _def.GetVariables()[row].LabelInPanel + " pressed" }, _speech.All);
        Assert.Single(_sent);
    }

    // ---- the display power keys show their unit's state (plan 04 task 7) ----

    /// <summary>A reading of the units, as the display service hands it on: noted, and the time of the reading with it.</summary>
    private void Units(int duState)
    {
        _def.UnitStates.Note(
            Enumerable.Range(1, 6).Select(t => new MSFSBlindAssist.Aircraft.A350.Display.A350UnitFacts(t * 1000, t, duState, 9, 9, 0, 0)).ToList(),
            DateTime.UtcNow);
        _def.NoteUnitsRead();
    }

    [Fact]
    public void A_power_key_label_reads_its_units_state_before_any_other_branch()
    {
        const string row = "A350_DISPLAY_EFIS_LEFT_PWR";
        Assert.Null(State(row));   // before the first reading: no state
        Units(2);
        Assert.Equal("On", State(row));
        Units(3);
        Assert.Equal("Failed", State(row));
        Units(1);
        Assert.Equal("Starting", State(row));
    }

    [Fact]
    public void A_pressed_power_key_whose_unit_changes_says_nothing()
    {
        const string row = "A350_DISPLAY_EFIS_LEFT_PWR";
        Units(0);   // off: the press switches it on
        var named = new List<string>();
        _def.UnitStates.Changed += keys => named.AddRange(keys);
        int polls = 0;
        _def.Delay = _ =>
        {
            if (++polls == 1) Units(2);
            return Task.CompletedTask;
        };
        Press(row);
        Assert.Empty(_speech.All);   // the label's repaint is what the reader says
        Assert.Contains(row, named);   // and the label is repainted for it
        Assert.Single(_sent);
    }

    [Fact]
    public void A_unit_that_only_reaches_starting_within_the_wait_says_nothing()
    {
        Units(0);
        _def.Delay = _ => { Units(1); return Task.CompletedTask; };
        Press("A350_DISPLAY_EFIS_LEFT_PWR");
        Assert.Empty(_speech.All);   // Starting is a change: the label says it, and the later On is the label's too
    }

    [Fact]
    public void A_press_with_no_state_change_still_says_pressed()
    {
        const string row = "A350_DISPLAY_SD_PWR";
        Units(3);   // failed, and stays failed
        int waited = 0;
        _def.Delay = ms => { waited += ms; return Task.CompletedTask; };
        Press(row);
        Assert.Equal(new[] { _def.GetVariables()[row].LabelInPanel + " pressed" }, _speech.All);
        Assert.InRange(waited, 1, 3000);   // confirmed promptly: the wait is never more than 3 seconds
        Assert.True(waited >= 2 * MSFSBlindAssist.Aircraft.A350.Display.A350PfdMonitor.PeriodMs);   // and spans two readings of the units
    }

    [Fact]
    public void A_press_whose_unit_readings_have_lapsed_says_pressed_at_once()
    {
        // A state the readings no longer feed is nothing read: no 2 s wait beside a label that shows no state (fix wave, item 4).
        const string row = "A350_DISPLAY_SD_PWR";
        Units(0);
        _now += (long)MSFSBlindAssist.Aircraft.A350.Display.A350PfdMonitor.MaxAge.TotalMilliseconds + 1;
        int waited = 0;
        _def.Delay = ms => { waited += ms; return Task.CompletedTask; };
        Press(row);
        Assert.Equal(new[] { _def.GetVariables()[row].LabelInPanel + " pressed" }, _speech.All);
        Assert.Equal(0, waited);
    }

    [Fact]
    public void A_press_whose_unit_readings_lapse_during_the_wait_says_pressed()
    {
        // A state turning unread mid-wait is no change the label shows: the press is confirmed in words, never left silent.
        const string row = "A350_DISPLAY_SD_PWR";
        Units(0);
        _def.Delay = _ =>
        {
            _now += (long)MSFSBlindAssist.Aircraft.A350.Display.A350PfdMonitor.MaxAge.TotalMilliseconds + 1;
            return Task.CompletedTask;
        };
        Press(row);
        Assert.Equal(new[] { _def.GetVariables()[row].LabelInPanel + " pressed" }, _speech.All);
    }

    [Fact]
    public void A_press_whose_unit_readings_are_fresh_still_waits_for_its_unit()
    {
        const string row = "A350_DISPLAY_SD_PWR";
        Units(0);
        _now += (long)MSFSBlindAssist.Aircraft.A350.Display.A350PfdMonitor.MaxAge.TotalMilliseconds;   // the oldest still fresh
        int waited = 0;
        _def.Delay = ms => { waited += ms; return Task.CompletedTask; };
        Press(row);
        Assert.Equal(new[] { _def.GetVariables()[row].LabelInPanel + " pressed" }, _speech.All);
        Assert.Equal(IniBuildsA350Definition.PowerKeyWaitMs, waited);
    }

    // ---- the OIS transfer keys read their own lights ----

    [Fact]
    public void A_transfer_key_reads_its_own_lights_and_says_nothing_when_pressed()
    {
        Set("INI_DU_DISPLAY_CYCLE_AVAIL_L", 1);
        Assert.Equal("On", State("A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT"));
        Set("INI_DU_DISPLAY_CYCLE_AVAIL_L", 0);
        Assert.Equal("Off", State("A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT"));
        Press("A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT");
        Assert.Empty(_speech.All);   // the label's state is the screen reader's
        // OIS ON CENTER has two lights, INOP and its own ON: the lit legends read together as every two-legend key reads, in the
        // cockpit's own words (the ON legend measured live 2026-12-18: INI_DU_OIS_ON_CENTER_ON_L lit by the key's own press).
        Set("INI_DU_OIS_ON_CENTER_INOP_L", 0);
        Set("INI_DU_OIS_ON_CENTER_ON_L", 0);
        Assert.Equal("Off", State("A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT"));
        Set("INI_DU_OIS_ON_CENTER_ON_L", 1);
        Assert.Equal("On", State("A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT"));
        Set("INI_DU_OIS_ON_CENTER_ON_L", 0);
        Set("INI_DU_OIS_ON_CENTER_INOP_L", 1);
        Assert.Equal("INOP", State("A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT"));
        Press("A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT");
        Assert.Empty(_speech.All);
    }

    // ---- culture ----

    [Fact]
    public void A_changed_row_formats_invariant_under_de_DE()
    {
        string[] rows =
        {
            "A350_IRS_IR_1", "A350_IRS_IR_2", "A350_IRS_IR_3", "A350_IRS_ADR_1", "A350_IRS_ADR_2", "A350_IRS_ADR_3",
        };
        string[] keys =
        {
            "A350_DISPLAY_OIS_LEFT_PWR", "A350_DISPLAY_OIS_RIGHT_PWR", "A350_DISPLAY_EFIS_LEFT_PWR", "A350_DISPLAY_EFIS_RIGHT_PWR",
            "A350_DISPLAY_PFDND_MFD_PWR", "A350_DISPLAY_SD_PWR",
        };
        List<string> Run(CultureInfo culture)
        {
            var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            try
            {
                _speech.All.Clear();
                var said = new List<string>();
                foreach (var row in rows)
                {
                    int n = row[^1] - '0';
                    string state = row.Contains("_IR_") ? $"INI_IR{n}_STATE" : $"INI_ADR{n}_BUTTON";
                    string fault = row.Contains("_IR_") ? $"INI_IR{n}_FAULT" : $"INI_ADR{n}_FAULT";
                    foreach (var (on, lit) in new[] { (1.0, 0.0), (0.0, 0.0), (1.0, 1.0), (0.0, 1.0) })
                    {
                        Set(state, on);
                        Set(fault, lit);
                        said.Add(State(row) ?? "unread");
                    }
                }
                foreach (var key in keys)
                    Press(key);
                said.AddRange(_speech.All);
                return said;
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = before;
            }
        }
        var invariant = Run(CultureInfo.InvariantCulture);
        Assert.Equal(invariant, Run(new CultureInfo("de-DE")));
        Assert.All(invariant, text => Assert.DoesNotContain(",", text));
    }
}
