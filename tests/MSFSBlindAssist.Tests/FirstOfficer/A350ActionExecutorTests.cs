using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.FirstOfficer.A350;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer;

/// <summary>An A350 definition that records every write the First Officer's executor asks of it, as the A380's does.</summary>
internal sealed class RecordingA350Definition : IniBuildsA350Definition
{
    private readonly object _gate = new();
    private readonly List<(string Key, double Value)> _writes = new();

    public (string Key, double Value)[] Writes
    {
        get { lock (_gate) return _writes.ToArray(); }
    }

    internal override A350WriteOutcome WriteRow(string varKey, double value, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (!GetVariables().ContainsKey(varKey))
            return A350WriteOutcome.NoSuchRow;
        lock (_gate) _writes.Add((varKey, value));
        return A350WriteOutcome.Sent;
    }

    internal override bool HoldForFirstOfficer(string key, bool down, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        lock (_gate) _writes.Add((key, down ? 1 : 0));
        return true;
    }

    public A350ActionExecutor Executor(params (string Name, double Value)[] seed)
    {
        CanLand = _ => true;
        var variables = GetVariables();
        var executor = new A350ActionExecutor();
        executor.SetSimConnect(SeededSimConnectCache.ConnectedWith(seed
            .Select(s => (variables.ContainsKey(s.Name) ? s.Name : KeyForInput(s.Name), s.Value)).ToArray()));
        executor.SetDefinition(this);
        executor.SetAnnouncer(new GatedSpeechCapture());
        return executor;
    }
}

public class A350ActionExecutorTests
{
    [Fact]
    public async Task A_row_is_written_through_the_definition()
    {
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor().Set("A350_LIGHTS_EXT_BEACON", 1));
        Assert.Equal(new[] { ("A350_LIGHTS_EXT_BEACON", 1.0) }, def.Writes);
    }

    // Never a silent success over a control nobody moved (FOA-4's lesson): the definition claims only its rows.
    [Fact]
    public async Task A_key_that_is_no_row_is_refused()
    {
        var def = new RecordingA350Definition();
        Assert.False(await def.Executor().Set("NOT_A_ROW", 1));
        Assert.Empty(def.Writes);
    }

    // The buttons flip what they switch: pressed only on a definite mismatch.
    [Theory]
    [InlineData("A350_LDG_AUTO_BRK", "INI_AUTOBRAKE_ARMED", 0, 1, true)]    // disarmed, wanted armed
    [InlineData("A350_LDG_AUTO_BRK", "INI_AUTOBRAKE_ARMED", 1, 1, false)]   // already armed: a second press would disarm
    [InlineData("A350_LDG_AUTO_BRK", "INI_AUTOBRAKE_ARMED", 1, 0, true)]
    [InlineData("A350_LDG_AUTO_BRK", "INI_AUTOBRAKE_ARMED", 0, 0, false)]
    [InlineData("A350_APU_START", "INI_APU_START_BUTTON", 0, 1, true)]
    [InlineData("A350_APU_START", "INI_APU_START_BUTTON", 1, 1, false)]
    [InlineData("A350_EFIS_BSK_2_LEFT", "INI_WXR_ON", 0, 1, true)]
    [InlineData("A350_EFIS_BSK_2_LEFT", "INI_WXR_ON", 1, 1, false)]
    [InlineData("A350_EFIS_BSK_2_RIGHT", "INI_WXR2_ON", 0, 1, true)]
    public async Task A_flipping_button_is_pressed_only_on_a_definite_mismatch(string key, string state, double now, int target, bool pressed)
    {
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor((state, now)).Set(key, target));
        Assert.Equal(pressed, def.Writes.Contains((key, 1.0)));
        Assert.Equal(pressed ? 1 : 0, def.Writes.Length);
    }

    [Fact]
    public async Task A_flipping_button_with_its_state_unread_is_refused_and_never_pressed()
    {
        var def = new RecordingA350Definition();
        Assert.False(await def.Executor().Set("A350_LDG_AUTO_BRK", 1));
        Assert.Empty(def.Writes);
    }

    [Theory]
    [InlineData(0, 0, 1, new[] { "A350_ELEC_EXT_1", "A350_ELEC_EXT_2" })]
    [InlineData(1, 0, 1, new[] { "A350_ELEC_EXT_2" })]
    [InlineData(1, 1, 1, new string[0])]
    [InlineData(1, 1, 0, new[] { "A350_ELEC_EXT_1", "A350_ELEC_EXT_2" })]
    [InlineData(0, 1, 0, new[] { "A350_ELEC_EXT_2" })]
    public async Task External_power_presses_each_button_that_differs(double a, double b, int target, string[] pressed)
    {
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor(("INI_GEN_EXT_A_ONLINE", a), ("INI_GEN_EXT_B_ONLINE", b)).Set(A350ActionExecutor.ExternalPowerKey, target));
        Assert.Equal(pressed, def.Writes.Select(w => w.Key).ToArray());
    }

    [Fact]
    public async Task External_power_unread_is_refused()
    {
        var def = new RecordingA350Definition();
        Assert.False(await def.Executor(("INI_GEN_EXT_A_ONLINE", 0)).Set(A350ActionExecutor.ExternalPowerKey, 1));
        Assert.Empty(def.Writes);
    }

    // Live 2026-10-30: the baro knob's PUSH is STD and its PULL QNH, each on either state and pressed again changing nothing.
    [Theory]
    [InlineData(true, "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH")]
    [InlineData(false, "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL")]
    public async Task The_baro_presses_both_knobs(bool std, string left, string right)
    {
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor().SetBaroStd(std));
        Assert.Equal(new[] { left, right }, def.Writes.Select(w => w.Key).ToArray());
    }

    // The owner, 2026-12-21: the First Officer never chooses the baro unit ([FOA-15]). The executor's old name for it is no key
    // any more: refused as any key that is no row, and neither selector is set.
    [Fact]
    public async Task The_baro_unit_is_no_key_of_the_executor()
    {
        var def = new RecordingA350Definition();
        Assert.False(await def.Executor(("XMLVAR_Baro_Selector_HPA_1", 0), ("XMLVAR_Baro_Selector_HPA_2", 0)).Set("BARO_UNIT_HPA", 1));
        Assert.Empty(def.Writes);
    }

    [Fact]
    public async Task The_seat_belt_automation_sets_on_or_auto_never_off()
    {
        var def = new RecordingA350Definition();
        var executor = def.Executor();
        await executor.SetSeatbeltSign(true);
        await executor.SetSeatbeltSign(false);
        Assert.Equal(new[] { ("A350_SIGNS_SEAT_BELTS", 0.0), ("A350_SIGNS_SEAT_BELTS", 1.0) }, def.Writes);
    }

    [Fact]
    public async Task A_held_test_presses_then_lets_go()
    {
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor().HoldAsync("A350_ECAM_TO_CONFIG", 10));
        Assert.Equal(new[] { ("A350_ECAM_TO_CONFIG", 1.0), ("A350_ECAM_TO_CONFIG", 0.0) }, def.Writes);
    }

    // The window closing mid-hold lets go at once (HeldPresses), not on the hold's own timer.
    [Fact]
    public async Task A_window_closing_mid_hold_lets_go_at_once()
    {
        var def = new RecordingA350Definition();
        var executor = def.Executor();
        var hold = executor.HoldAsync("A350_FIRE_TEST", 60_000);
        for (int n = 0; n < 200 && def.Writes.Length == 0; n++) await Task.Delay(10);
        Assert.Single(def.Writes);
        executor.ReleaseHeldPresses();
        Assert.Equal(2, def.Writes.Length);
    }

    // ---- 2.0.0: the momentary keys that show their state on lamps or in a unit (plan v2-06, Task 7) ----

    /// <summary>A lamp-read key's state as the executor reads it: the state a test holds, which a press of the key changes (the
    /// aircraft takes the press on a later frame, here at the first wait after it).</summary>
    private sealed class FakeKey
    {
        public string? State;
        public string? AfterPress;
    }

    private static A350ActionExecutor ExecutorFor(RecordingA350Definition def, FakeKey key, GatedSpeechCapture speech)
    {
        var executor = def.Executor();
        executor.SetAnnouncer(speech);
        executor.RowState = _ => key.State;
        executor.Delay = _ =>
        {
            if (def.Writes.Length > 0 && key.AfterPress != null) key.State = key.AfterPress;
            return Task.CompletedTask;
        };
        return executor;
    }

    [Theory]
    [InlineData("A350_IRS_IR_1", "Off", 1, true, "On")]
    [InlineData("A350_IRS_IR_2", "On", 1, false, null)]       // already on: a press would change nothing the flow wants
    [InlineData("A350_IRS_ADR_3", "Fault", 1, false, null)]   // a fault lamp over an on key reads on
    [InlineData("A350_IRS_ADR_1", "Fault and off", 1, true, "On")]
    [InlineData("A350_IRS_IR_3", "On", 0, true, "Off")]
    [InlineData("A350_IRS_IR_3", "Off", 0, false, null)]
    [InlineData("A350_DISPLAY_SD_PWR", "Off", 1, true, "On")]
    [InlineData("A350_DISPLAY_SD_PWR", "On", 1, false, null)]
    public async Task A_momentary_step_presses_only_to_change_the_state(string key, string now, int target, bool pressed, string? after)
    {
        var def = new RecordingA350Definition();
        var fake = new FakeKey { State = now, AfterPress = after };
        Assert.True(await ExecutorFor(def, fake, new GatedSpeechCapture()).Set(key, target));
        Assert.Equal(pressed ? new[] { (key, 1.0) } : new (string, double)[0], def.Writes);
    }

    [Fact]
    public async Task A_momentary_step_the_aircraft_does_not_take_fails_after_one_press()
    {
        var def = new RecordingA350Definition();
        var fake = new FakeKey { State = "Off", AfterPress = null };   // a press that changes nothing (the ADIRS mode at OFF)
        Assert.False(await ExecutorFor(def, fake, new GatedSpeechCapture()).Set("A350_IRS_IR_1", 1));
        Assert.Single(def.Writes);
    }

    // A flow's step on a control whose state is unread fails aloud; it never presses on a guess.
    [Theory]
    [InlineData("A350_IRS_IR_1")]
    [InlineData("A350_DISPLAY_OIS_LEFT_PWR")]   // in this tree the display units' state is unread: the seam says null
    [InlineData("A350_DISPLAY_EFIS_RIGHT_PWR")]
    public async Task An_unread_state_fails_the_step_aloud(string key)
    {
        var def = new RecordingA350Definition();
        var speech = new GatedSpeechCapture();
        var fake = new FakeKey { State = null };
        Assert.False(await ExecutorFor(def, fake, speech).Set(key, 1));
        Assert.Empty(def.Writes);
        string said = Assert.Single(speech.All);
        Assert.Contains("state could not be read", said);
        Assert.Contains(def.GetVariables()[key].DisplayName, said);
    }

    // [A350-25]: the First Officer names a row by its DisplayName, with its side, never its label in a side's panel (side dropped).
    // No lamp-read key sits on a side's panel today, so the panel label is stood in to tell the two apart (final review 4, Minor 6).
    [Fact]
    public async Task An_unread_key_is_named_with_its_side_never_its_panel_label()
    {
        var def = new RecordingA350Definition();
        var speech = new GatedSpeechCapture();
        var variable = def.GetVariables()["A350_DISPLAY_OIS_LEFT_PWR"];
        variable.PanelLabel = "OIS power";
        Assert.False(await ExecutorFor(def, new FakeKey { State = null }, speech).Set("A350_DISPLAY_OIS_LEFT_PWR", 1));
        Assert.Equal($"{variable.DisplayName} state could not be read", Assert.Single(speech.All));
    }

    // One step on several unread keys says it once, naming the first; the step fails and nothing is pressed.
    [Fact]
    public async Task Several_unread_keys_in_one_step_are_said_once()
    {
        var def = new RecordingA350Definition();
        var speech = new GatedSpeechCapture();
        var executor = ExecutorFor(def, new FakeKey { State = null }, speech);
        var step = new FlowStep<A350StateEvaluator>
        {
            Id = "TEST_KEYS", Label = "keys",
            ActionType = FlowStepActionType.SetSwitchMultiple,
            MultiActions = new() { ("A350_IRS_IR_1", 1), ("A350_IRS_IR_2", 1), ("A350_IRS_ADR_1", 1) },
        };
        Assert.False(await executor.ExecuteStepAsync(step));
        Assert.Empty(def.Writes);
        string said = Assert.Single(speech.All);
        Assert.Contains(def.GetVariables()["A350_IRS_IR_1"].DisplayName, said);
        // A later step says its own.
        Assert.False(await executor.ExecuteStepAsync(step));
        Assert.Equal(2, speech.All.Count);
    }

    [Fact]
    public async Task A_state_the_row_does_not_say_as_on_or_off_is_unread()
    {
        var def = new RecordingA350Definition();
        var speech = new GatedSpeechCapture();
        Assert.False(await ExecutorFor(def, new FakeKey { State = "Starting" }, speech).Set("A350_DISPLAY_SD_PWR", 1));
        Assert.Empty(def.Writes);
        Assert.Single(speech.All);
    }

    // The definition's own description is the default source: nothing is cached for an IR key, so it reads unread.
    [Fact]
    public async Task A_key_whose_lamps_the_definition_has_not_read_fails_aloud_without_a_fake()
    {
        var def = new RecordingA350Definition();
        var executor = def.Executor();
        var speech = new GatedSpeechCapture();
        executor.SetAnnouncer(speech);
        Assert.False(await executor.Set("A350_IRS_ADR_2", 1));
        Assert.Empty(def.Writes);
        Assert.Single(speech.All);
    }

    // A stepped ND knob: stepped until a later read shows the position (the state read through the definition), never on a guess.
    [Theory]
    [InlineData("A350_EFIS_MODE_LEFT", "INI_EFIS_L_AVAIL", 0, 3, 3)]    // ARC from LS: three steps up
    [InlineData("A350_EFIS_MODE_LEFT", "INI_EFIS_L_AVAIL", 3, 0, 3)]    // LS from ARC
    [InlineData("A350_EFIS_MODE_LEFT", "INI_EFIS_L_AVAIL", 3, 3, 0)]    // already there: nothing sent
    public async Task A_stepped_step_reaches_its_position(string key, string avail, double from, int to, int events)
    {
        double knob = from;
        var sent = new List<string>();
        var sim = SeededSimConnectCache.ConnectedWith();
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Send = (_, rpn) => { sent.Add(rpn); knob = to; },
            Cached = (_, k) => k == "A350_IN_" + avail || k == "A350_IN_INI_FMS_SELECTOR" ? 1 : null,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(knob),
        };
        def.Attach(sim);
        var executor = new A350ActionExecutor();
        executor.SetSimConnect(sim);
        executor.SetDefinition(def);
        executor.SetAnnouncer(new GatedSpeechCapture());
        Assert.True(await executor.Set(key, to));
        Assert.Equal(events, sent.Sum(rpn => System.Text.RegularExpressions.Regex.Matches(rpn, @"\(>B:").Count));
    }

    [Fact]
    public async Task A_stepped_step_the_knob_does_not_follow_fails_and_stops_at_the_step_limit()
    {
        var sent = new List<string>();
        var sim = SeededSimConnectCache.ConnectedWith();
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Send = (_, rpn) => sent.Add(rpn),
            Cached = (_, k) => k == "A350_IN_INI_EFIS_L_AVAIL" || k == "A350_IN_INI_FMS_SELECTOR" ? 1 : null,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(0),   // the knob never moves
        };
        def.Attach(sim);
        var executor = new A350ActionExecutor();
        executor.SetSimConnect(sim);
        executor.SetDefinition(def);
        executor.SetAnnouncer(new GatedSpeechCapture());
        Assert.False(await executor.Set("A350_EFIS_MODE_LEFT", 3));
        Assert.True(sent.Sum(rpn => System.Text.RegularExpressions.Regex.Matches(rpn, @"\(>B:").Count) <= A350SteppedSelector.MaxSteps);
    }

    [Fact]
    public void A_detached_executor_is_not_available()
    {
        var executor = new A350ActionExecutor();
        Assert.False(executor.IsAvailable);
    }
}
