using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Review 2026-10-29: a press or a step was never confirmed (panels minor 3), while the A380, the A320 and MainForm's
/// generic button say "&lt;name&gt; pressed" for an action with no readable state ([CORE-7]); and the FCU altitude and baro
/// windows said nothing when changed elsewhere (parity task 9), as the A300 and the A380 say them.
/// </summary>
public class A350PanelConfirmationTests
{
    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly List<string> _sent = new();
    private readonly IniBuildsA350Definition _def;
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());

    public A350PanelConfirmationTests()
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
            IsMuted = key => _muted.Contains(key),
        };
        _def.Attach(_sim);
    }

    private static A350PlacedRow Row(string controlId, A350RowAction action) =>
        Placement.RowsByPanel.Values.SelectMany(r => r).First(r => r.Control?.Id == controlId && r.Action == action);

    private static A350FcuWindow Window(string name) => A350FcuWindows.All.Single(w => w.Name == name);

    /// <summary>The cache key each window input streams under: its first under the window's own key.</summary>
    private static string InputKey(A350FcuWindow window, string input) =>
        input == window.Inputs[0] ? window.Key : A350PanelLamps.InputKey(input);

    /// <summary>Delivers each named input of a window (cached first, as MainForm caches before it dispatches).</summary>
    private void Deliver(A350FcuWindow window, params (string Input, double Value)[] inputs)
    {
        foreach (var (input, value) in inputs)
            _cache[InputKey(window, input)] = value;
        foreach (var (input, value) in inputs)
            _def.ProcessSimVarUpdate(InputKey(window, input), value, _speech);
    }

    private void BatchAfter(int ms)
    {
        _now += ms;
        _def.OnContinuousBatchDelivered(0);
    }

    private void Press(A350PlacedRow row, double value = 1) =>
        _def.HandleUIVariableSet(row.Key, value, _def.GetVariables()[row.Key], _sim, _speech);

    private static readonly (string, double)[] CaptainQnh =
    {
        ("KOHLSMAN SETTING MB:1", 1013.25), ("XMLVAR_Baro1_Mode", 0), ("XMLVAR_Baro_Selector_HPA_1", 1),
        ("INI_BARO_PRESET_CPT", 1013), ("INI_BARO_PRESET_CPT_SHOW", 0),
    };

    // ---- the windows that speak on their own ----

    [Fact]
    public void An_altitude_window_change_made_elsewhere_is_said_at_the_batch_end()
    {
        var alt = Window("Altitude window");
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        BatchAfter(1000);
        Assert.Empty(_speech.All);   // the first values are a baseline
        Deliver(alt, ("INI_ALTITUDE_DIAL", 13000));
        Assert.Empty(_speech.All);   // staged: said once its batch has finished
        BatchAfter(1000);
        Assert.Equal(new[] { "Altitude 13000 feet" }, _speech.All);
    }

    private static readonly (string, double)[] HeadingIn =
    {
        ("INI_HEADING_DIAL", 160), ("INI_TRK_DIAL", 0), ("INI_TRACK_FPA_STATE", 0), ("INI_FCU_HDG_DASHED", 0), ("INI_FCU_HDG_DOT", 0),
        ("INI_ROLL_MODE", 2), ("INI_PITCH_MODE", 12),
    };

    // Live 2026-11-03: the emergency descent engaged from NAV turned the selected heading a degree a second (160 to 130, then 122 to
    // 98 on a second flight), each degree said. INI_PITCH_MODE reads 33 while EMER DES flies, 9 from ALT* (where the turn stops) and
    // 6 at ALT; the roll mode stays HDG's 2. The turn is the aircraft's own: said once, when the window has stood still.
    [Fact]
    public void The_emergency_descents_heading_turn_is_said_once_when_settled()
    {
        var hdg = Window("Heading window");
        Deliver(hdg, HeadingIn);
        BatchAfter(1000);
        Deliver(hdg, ("INI_PITCH_MODE", 33));
        for (int heading = 159; heading >= 130; heading--)
        {
            Deliver(hdg, ("INI_HEADING_DIAL", heading));
            BatchAfter(1000);
        }
        Assert.Empty(_speech.All);
        for (int i = 0; i < 10; i++)
            BatchAfter(1000);
        Assert.Equal(new[] { "Heading 130 degrees" }, _speech.All);
    }

    // Live 2026-12-26 (UAE841, the automatic descent from FL220): a degree or two every few seconds, ten headings said in 90 s.
    [Fact]
    public void A_slow_turn_of_the_emergency_descent_is_not_said_at_each_pause()
    {
        var hdg = Window("Heading window");
        Deliver(hdg, HeadingIn);
        BatchAfter(1000);
        Deliver(hdg, ("INI_PITCH_MODE", 33));
        foreach (var (heading, seconds) in new[] { (303, 6), (302, 3), (301, 7), (302, 4), (295, 5), (293, 5), (291, 10) })
        {
            Deliver(hdg, ("INI_HEADING_DIAL", heading));
            for (int i = 0; i < seconds; i++)
                BatchAfter(1000);
        }
        Assert.Equal(new[] { "Heading 291 degrees" }, _speech.All);
    }

    // The heading knob pushed (or NAV taken) within the settle time: the window shows dashes, so its last heading is said no more.
    [Fact]
    public void A_heading_the_descent_turned_to_is_not_said_once_the_window_is_dashed()
    {
        var hdg = Window("Heading window");
        Deliver(hdg, HeadingIn);
        BatchAfter(1000);
        Deliver(hdg, ("INI_PITCH_MODE", 33));
        Deliver(hdg, ("INI_HEADING_DIAL", 291));
        BatchAfter(1000);
        Deliver(hdg, ("INI_FCU_HDG_DASHED", 1));
        for (int i = 0; i < 12; i++)
            BatchAfter(1000);
        Assert.Empty(_speech.All);
        // Pulled again after the descent, the window shows a heading nobody was told.
        Deliver(hdg, ("INI_PITCH_MODE", 6));
        Deliver(hdg, ("INI_FCU_HDG_DASHED", 0));
        BatchAfter(1000);
        Assert.Equal(new[] { "Heading 291 degrees" }, _speech.All);
    }

    [Fact]
    public void A_heading_turned_during_alt_star_after_the_descent_is_said_at_the_batch_end()
    {
        var hdg = Window("Heading window");
        Deliver(hdg, HeadingIn);
        BatchAfter(1000);
        Deliver(hdg, ("INI_PITCH_MODE", 9), ("INI_ROLL_MODE", 3));
        Deliver(hdg, ("INI_HEADING_DIAL", 170));
        BatchAfter(1000);
        Assert.Equal(new[] { "Heading 170 degrees" }, _speech.All);
    }

    [Fact]
    public void A_heading_turned_outside_the_emergency_descent_is_said_at_the_batch_end()
    {
        var hdg = Window("Heading window");
        Deliver(hdg, HeadingIn);
        BatchAfter(1000);
        Deliver(hdg, ("INI_HEADING_DIAL", 170));
        BatchAfter(1000);
        Assert.Equal(new[] { "Heading 170 degrees" }, _speech.All);
    }

    [Fact]
    public void A_muted_window_says_nothing()
    {
        var alt = Window("Altitude window");
        _muted.Add(alt.Key);
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        BatchAfter(1000);
        Deliver(alt, ("INI_ALTITUDE_DIAL", 13000));
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void Each_speaking_window_has_its_ctrl_m_row_and_no_other_window_does()
    {
        var rows = MonitorRowBuilder.Build(_def.GetVariables()).ToList();
        foreach (var name in A350FcuCallouts.Speaking)
            Assert.Equal(name, Assert.Single(rows, r => r.Key == Window(name).Key).Label);
        foreach (var window in A350FcuWindows.All.Where(w => !A350FcuCallouts.Speaking.Contains(w.Name)))
            Assert.DoesNotContain(rows, r => r.Key == window.Key);
    }

    [Fact]
    public void A_baro_unit_changed_elsewhere_says_the_setting_in_the_new_unit()
    {
        var baro = Window("Captain baro");
        Deliver(baro, CaptainQnh);
        BatchAfter(1000);
        Deliver(baro, ("XMLVAR_Baro_Selector_HPA_1", 0));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 29.92 inches" }, _speech.All);
    }

    // The A380 says nothing back for a unit the pilot picked: its control said it (here the unit selector's combo, "in Hg").
    // 2.0.0: the unit is a two-position selector row, picked by a set of 0 (in Hg) or 1 (hPa).
    [Fact]
    public void A_baro_unit_pressed_in_msfsba_is_not_said_back()
    {
        var baro = Window("Captain baro");
        Deliver(baro, CaptainQnh);
        BatchAfter(1000);
        Press(Row("AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT", A350RowAction.Set), 0);
        Deliver(baro, ("XMLVAR_Baro_Selector_HPA_1", 0));
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    private const string UnitLeft = "A350_EFIS_QNH_UNIT_SELECTOR_LEFT", UnitRight = "A350_EFIS_QNH_UNIT_SELECTOR_RIGHT";

    // 2.0.0: the two sides' unit variables are linked (a pick on one side moves both, measured). One pick made in MSFSBA is one
    // interaction: neither side's baro window says its setting for it, and the other side's unit row following is not said either.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_baro_unit_picked_in_msfsba_is_quiet_on_both_sides_whichever_side_followed(int pickedSide)
    {
        var captain = Window("Captain baro");
        var firstOfficer = Window("First officer baro");
        Deliver(captain, CaptainQnh);
        Deliver(firstOfficer, FirstOfficerQnh);
        BatchAfter(1000);
        var (picked, other) = pickedSide == 1 ? (UnitLeft, UnitRight) : (UnitRight, UnitLeft);
        Press(Row(pickedSide == 1 ? "AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT" : "AIRLINER_EFIS_QNH_UNIT_SELECTOR_RIGHT", A350RowAction.Set), 0);
        // The aircraft moves both sides' shown unit (XMLVAR_Baro_Selector_HPA_n, measured 2026-12-19), which both rows read; the other
        // side's own _SOUND variable does not follow, and no row reads it.
        Deliver(captain, ("XMLVAR_Baro_Selector_HPA_1", 0));
        Deliver(firstOfficer, ("XMLVAR_Baro_Selector_HPA_2", 0));
        Assert.True(_def.ProcessSimVarUpdate(picked, 0, _speech));
        Assert.True(_def.ProcessSimVarUpdate(other, 0, _speech));   // consumed: MainForm's generic announce never sees it
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public async Task A_baro_unit_set_from_the_altimeter_window_is_quiet_on_the_side_it_did_not_name()
    {
        var captain = Window("Captain baro");
        var firstOfficer = Window("First officer baro");
        Deliver(captain, CaptainQnh);
        Deliver(firstOfficer, FirstOfficerQnh);
        BatchAfter(1000);
        // The window's picker sets side 1 only; side 2 then reads equal and is never set (the link).
        bool captainInInches = false;
        await MSFSBlindAssist.Forms.A350.A350BaroPicks.SetUnitAsync(true, side => Task.FromResult<bool?>(side == 1 ? captainInInches : true),
            (side, inches) =>
            {
                _def.PressRow(side == 1 ? UnitLeft : UnitRight, _sim, _speech, inches ? 0 : 1);
                if (side == 1) captainInInches = inches;
            },
            _ => Task.CompletedTask, () => _now, () => false);
        Deliver(captain, ("XMLVAR_Baro_Selector_HPA_1", 0));
        Deliver(firstOfficer, ("XMLVAR_Baro_Selector_HPA_2", 0));
        Assert.True(_def.ProcessSimVarUpdate(UnitRight, 0, _speech));
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    // Owner check 53 (2026-12-20, "Two sentences"): the cockpit's selector moves both sides, and the app said four sentences at once,
    // each side's altimeter in the new unit and each side's "baro unit: in Hg". The altimeter sentences name the unit, so the unit
    // rows' own sentences go (consumed: MainForm's generic announce never sees them; the combo still follows).
    [Fact]
    public void A_baro_unit_changed_in_the_cockpit_says_the_two_altimeter_sentences_only()
    {
        var captain = Window("Captain baro");
        var firstOfficer = Window("First officer baro");
        Deliver(captain, CaptainQnh);
        Deliver(firstOfficer, FirstOfficerQnh);
        BatchAfter(1000);
        Assert.True(_def.ProcessSimVarUpdate(UnitLeft, 0, _speech));
        Assert.True(_def.ProcessSimVarUpdate(UnitRight, 0, _speech));
        Deliver(captain, ("XMLVAR_Baro_Selector_HPA_1", 0));
        Deliver(firstOfficer, ("XMLVAR_Baro_Selector_HPA_2", 0));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 29.92 inches", "First officer altimeter 29.92 inches" }, _speech.All);
        _speech.All.Clear();
        Deliver(captain, ("XMLVAR_Baro_Selector_HPA_1", 1));
        Deliver(firstOfficer, ("XMLVAR_Baro_Selector_HPA_2", 1));
        Assert.True(_def.ProcessSimVarUpdate(UnitLeft, 1, _speech));
        Assert.True(_def.ProcessSimVarUpdate(UnitRight, 1, _speech));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 1013 hectopascals", "First officer altimeter 1013 hectopascals" }, _speech.All);
    }

    // On STD with no preset in view the altimeter says "standard", which names no unit: there the unit row still says the change.
    [Fact]
    public void A_baro_unit_changed_in_the_cockpit_on_std_is_still_said_by_its_row()
    {
        var captain = Window("Captain baro");
        Deliver(captain, CaptainQnh);
        Deliver(captain, ("XMLVAR_Baro1_Mode", 3));
        BatchAfter(1000);
        Assert.False(_def.ProcessSimVarUpdate(UnitLeft, 0, _speech));
        Deliver(captain, ("INI_BARO_PRESET_CPT_SHOW", 1));   // a preset in view names the unit: its sentence says it
        Assert.True(_def.ProcessSimVarUpdate(UnitLeft, 1, _speech));
    }

    [Fact]
    public void A_baro_unit_changed_in_the_cockpit_is_said_by_its_row_while_the_altimeter_call_out_is_muted()
    {
        var captain = Window("Captain baro");
        _muted.Add(captain.Key);
        Deliver(captain, CaptainQnh);
        BatchAfter(1000);
        Assert.False(_def.ProcessSimVarUpdate(UnitLeft, 0, _speech));
    }

    // ---- a typed QNH and the other side following it (owner check 41, "Captain's only") ----

    private readonly Dictionary<string, double> _fresh = new(StringComparer.Ordinal);

    /// <summary>Both sides on QNH 1013 hectopascals, each window's baseline taken; the typed path's reads answer at once.</summary>
    private void BothSidesOnQnh()
    {
        foreach (var (window, inputs) in new[] { (Window("Captain baro"), CaptainQnh), (Window("First officer baro"), FirstOfficerQnh) })
        {
            foreach (var (input, value) in inputs)
                _cache[_def.KeyForInput(input)] = value;   // what the entry plans from
            Deliver(window, inputs);
        }
        BatchAfter(1000);
        _def.Delay = _ => Task.CompletedTask;
        _def.ReadFresh = (_, key, _) => Task.FromResult(_fresh.TryGetValue(key, out var v) ? v : (double?)null);
    }

    private static string QnhRow(int side) => side == 1 ? "A350_CAPT_QNH_SET" : "A350_FO_QNH_SET";
    private static string Who(int side) => side == 1 ? "Captain" : "First officer";
    private static A350FcuWindow Baro(int side) => Window(side == 1 ? "Captain baro" : "First officer baro");

    /// <summary>Types a QNH into a side's row (section Glareshield, its EFIS panel), the typed side reading back <paramref name="landed"/>.</summary>
    private void TypeQnh(int side, double typed, double landed)
    {
        _fresh[_def.KeyForInput($"KOHLSMAN SETTING MB:{side}")] = landed;
        _def.HandleUIVariableSet(QnhRow(side), typed, _def.GetVariables()[QnhRow(side)], _sim, _speech);
    }

    // Measured 2026-12-20 at KDEN: typing 1013 into the captain's box said "First officer altimeter 1013 hectopascals", then
    // "Captain altimeter set 1013 hectopascals". While the other side follows to the same value only the confirmation is said, the
    // other side arriving before or after the typed one.
    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public void A_typed_qnh_the_other_side_follows_to_the_same_value_says_only_its_confirmation(int side, bool otherFirst)
    {
        BothSidesOnQnh();
        TypeQnh(side, 1015, 1015);
        Assert.Equal(new[] { $"{Who(side)} altimeter set 1015 hectopascals" }, _speech.All);
        var arrivals = new[] { side, 3 - side };
        if (otherFirst) Array.Reverse(arrivals);
        foreach (int arriving in arrivals)
        {
            Deliver(Baro(arriving), ($"KOHLSMAN SETTING MB:{arriving}", 1015));
            BatchAfter(1000);
        }
        for (int i = 0; i < 5; i++)
            BatchAfter(1000);
        Assert.Equal(new[] { $"{Who(side)} altimeter set 1015 hectopascals" }, _speech.All);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_typed_qnh_where_the_other_side_ends_at_another_value_says_that_side(int side)
    {
        BothSidesOnQnh();
        TypeQnh(side, 1015, 1015);
        Deliver(Baro(3 - side), ($"KOHLSMAN SETTING MB:{3 - side}", 1014));
        Deliver(Baro(side), ($"KOHLSMAN SETTING MB:{side}", 1015));
        for (int i = 0; i < 5; i++)
            BatchAfter(1000);
        Assert.Equal(new[] { $"{Who(side)} altimeter set 1015 hectopascals", $"{Who(3 - side)} altimeter 1014 hectopascals" }, _speech.All);
    }

    [Fact]
    public void The_other_side_changing_on_its_own_later_is_still_said()
    {
        BothSidesOnQnh();
        TypeQnh(1, 1015, 1015);
        Deliver(Baro(2), ("KOHLSMAN SETTING MB:2", 1015));
        Deliver(Baro(1), ("KOHLSMAN SETTING MB:1", 1015));
        for (int i = 0; i < 5; i++)
            BatchAfter(1000);
        Deliver(Baro(2), ("KOHLSMAN SETTING MB:2", 1020));   // turned in the cockpit, long after the entry
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter set 1015 hectopascals", "First officer altimeter 1020 hectopascals" }, _speech.All);
    }

    [Fact]
    public void A_side_changing_with_no_typed_qnh_is_said_at_the_batch_end()
    {
        BothSidesOnQnh();
        Deliver(Baro(2), ("KOHLSMAN SETTING MB:2", 1015));
        BatchAfter(1000);
        Assert.Equal(new[] { "First officer altimeter 1015 hectopascals" }, _speech.All);
    }

    [Fact]
    public void A_baro_unit_row_changing_with_no_msfsba_pick_before_it_is_not_consumed()
    {
        // The side's altimeter unread, so no altimeter sentence names the unit: MainForm says it, as it says any change made elsewhere.
        Assert.False(_def.ProcessSimVarUpdate(UnitRight, 0, _speech));
        Press(Row("AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT", A350RowAction.Set), 0);
        BatchAfter(5000);   // the pick's window is long over
        Assert.False(_def.ProcessSimVarUpdate(UnitRight, 1, _speech));
    }

    /// <summary>A sim variable delivered: every key registered on it is cached, as SimConnect delivers it to each.</summary>
    private void Sim(string lvar, double value)
    {
        foreach (var (key, def) in _def.GetVariables())
            if (def.Name == lvar)
                _cache[key] = value;
    }

    private static string UnitSet(int side, int value) =>
        $"{value} (>B:AIRLINER_EFIS_QNH_UNIT_SELECTOR_{(side == 1 ? "LEFT" : "RIGHT")}_Set)";

    // Measured 2026-12-19: a unit pick on one side moves both sides' shown unit
    // (XMLVAR_Baro_Selector_HPA_n), while the other side's own _SOUND variable stays at what it last wrote. The rows read the XMLVAR.
    private void BothOnHectopascals()
    {
        foreach (int side in new[] { 1, 2 })
        {
            Sim($"XMLVAR_Baro_Selector_HPA_{side}", 1);
            Sim($"INI_Baro_Selector_HPA_{side}_SOUND", 1);
        }
    }

    // The PFD window's "Baro unit" item toggles the row: it flips the unit the aircraft shows, and its write goes out (02-controls Task 5,
    // the deferred line: the toggle's write had no test of its own).
    [Fact]
    public void The_pfd_baro_unit_toggle_flips_the_unit_the_aircraft_shows_and_its_write_goes_out()
    {
        BothOnHectopascals();
        Sim("XMLVAR_Baro_Selector_HPA_2", 0);   // the captain's pick moved the first officer's side to inches; its _SOUND still reads 1
        Assert.Equal(0, _def.ToggleState(UnitRight, _sim));
        _def.PressToggleFromWindow(UnitRight, _sim, _speech);
        Assert.Equal(new[] { UnitSet(2, 1) }, _sent);
    }

    [Fact]
    public void An_unread_baro_unit_has_nothing_to_flip_from()
    {
        Assert.Null(_def.ToggleState(UnitLeft, _sim));
    }

    // Final review 4, Important 2: a pick on one side after a pick on the other, which the link carried to both sides.
    [Fact]
    public void A_baro_unit_pick_after_the_other_sides_pick_sends_its_write()
    {
        BothOnHectopascals();
        Press(Row("AIRLINER_EFIS_QNH_UNIT_SELECTOR_RIGHT", A350RowAction.Set), 0);
        Assert.Equal(new[] { UnitSet(2, 0) }, _sent);
        Sim("XMLVAR_Baro_Selector_HPA_1", 0);
        Sim("XMLVAR_Baro_Selector_HPA_2", 0);
        Sim("INI_Baro_Selector_HPA_2_SOUND", 0);   // the captain's _SOUND stays at 1
        _sent.Clear();
        Press(Row("AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT", A350RowAction.Set), 1);
        Assert.Equal(new[] { UnitSet(1, 1) }, _sent);
    }

    [Fact]
    public void A_baro_unit_pick_of_the_unit_already_shown_sends_and_says_nothing()
    {
        BothOnHectopascals();
        Sim("XMLVAR_Baro_Selector_HPA_1", 0);
        Sim("XMLVAR_Baro_Selector_HPA_2", 0);   // the first officer's pick moved both; the captain's _SOUND still reads 1
        Press(Row("AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT", A350RowAction.Set), 0);
        Assert.Empty(_sent);
        Assert.Empty(_speech.All);   // the screen reader said the combo's pick; the unit is already shown
    }

    [Theory]
    [InlineData(UnitLeft, "XMLVAR_Baro_Selector_HPA_1")]
    [InlineData(UnitRight, "XMLVAR_Baro_Selector_HPA_2")]
    public void A_baro_unit_rows_combo_shows_the_unit_the_aircraft_shows(string row, string shown)
    {
        var def = _def.GetVariables()[row];
        Assert.Equal(shown, def.Name);
        Assert.Equal("in Hg", def.ValueDescriptions[0]);
        Assert.Equal("hPa", def.ValueDescriptions[1]);
    }

    [Fact]
    public void A_baro_going_to_std_says_standard_and_its_preset_going_out_of_view_is_quiet()
    {
        var baro = Window("Captain baro");
        Deliver(baro, CaptainQnh);
        BatchAfter(1000);
        Deliver(baro, ("XMLVAR_Baro1_Mode", 3));
        BatchAfter(1000);
        Deliver(baro, ("INI_BARO_PRESET_CPT", 1015), ("INI_BARO_PRESET_CPT_SHOW", 1));
        BatchAfter(1000);
        Deliver(baro, ("INI_BARO_PRESET_CPT_SHOW", 0));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter standard", "Captain altimeter preset 1015 hectopascals" }, _speech.All);
    }

    // Plan 28's first flight (00:02:53 at the transition level, 00:34:38 from the altimeter dialog at the gate): leaving STD said four
    // lines at once, "Captain altimeter 1013 hectopascals" and the first officer's, then both at 1020. The mode streams in one batch and
    // the sim's own setting (KOHLSMAN SETTING, 1013.25 while on STD) in another, 3 ms apart: the first batch's end said the STD value on
    // its way. Leaving STD says the setting it settles on, once a side.
    private static readonly (string, double)[] FirstOfficerQnh =
    {
        ("KOHLSMAN SETTING MB:2", 1013.25), ("XMLVAR_Baro2_Mode", 0), ("XMLVAR_Baro_Selector_HPA_2", 1),
        ("INI_BARO_PRESET_FO", 1013), ("INI_BARO_PRESET_FO_SHOW", 0),
    };

    [Fact]
    public void Leaving_std_says_each_sides_setting_once_not_the_passing_1013()
    {
        var cpt = Window("Captain baro");
        var fo = Window("First officer baro");
        Deliver(cpt, CaptainQnh);
        Deliver(fo, FirstOfficerQnh);
        BatchAfter(1000);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 3));
        Deliver(fo, ("XMLVAR_Baro2_Mode", 3));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter standard", "First officer altimeter standard" }, _speech.All);
        _speech.All.Clear();
        // The knob pulled: the modes arrive in one batch, the settings (the QNH, 1020) in the next, 3 ms later.
        BatchAfter(997);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 0));
        Deliver(fo, ("XMLVAR_Baro2_Mode", 0));
        BatchAfter(0);
        Deliver(cpt, ("KOHLSMAN SETTING MB:1", 1020));
        Deliver(fo, ("KOHLSMAN SETTING MB:2", 1020));
        BatchAfter(3);
        for (int i = 0; i < 3; i++)
            BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 1020 hectopascals", "First officer altimeter 1020 hectopascals" }, _speech.All);
        // A real change of the setting later is said at once, at its batch end.
        _speech.All.Clear();
        Deliver(cpt, ("KOHLSMAN SETTING MB:1", 1019));
        BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 1019 hectopascals" }, _speech.All);
    }

    // A QNH that really is 1013 after STD is still said, once it has stood still.
    [Fact]
    public void Leaving_std_onto_1013_says_1013_once()
    {
        var cpt = Window("Captain baro");
        Deliver(cpt, CaptainQnh);
        BatchAfter(1000);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 3));
        BatchAfter(1000);
        _speech.All.Clear();
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 0));
        for (int i = 0; i < 3; i++)
            BatchAfter(1000);
        Assert.Equal(new[] { "Captain altimeter 1013 hectopascals" }, _speech.All);
    }

    [Fact]
    public void Leaving_std_on_a_muted_side_says_nothing()
    {
        var cpt = Window("Captain baro");
        _muted.Add(cpt.Key);
        Deliver(cpt, CaptainQnh);
        BatchAfter(1000);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 3));
        BatchAfter(1000);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 0));
        BatchAfter(1000);
        Deliver(cpt, ("KOHLSMAN SETTING MB:1", 1020));
        for (int i = 0; i < 3; i++)
            BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    // Review of PR 392: a reconnect delivers every value anew, but a window whose words had not changed was dropped before the shared
    // call-out saw it, so nothing counted as delivered and the settle ran to its ceiling, about 30 s, a dialed value unheard in it.
    [Fact]
    public void After_a_reconnect_the_unchanged_windows_end_the_settle()
    {
        var alt = Window("Altitude window");
        void Batch() { _now += 1000; _def.OnContinuousBatchDelivered(1); }
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        Batch();
        _def.OnSimContextReset();   // what MainForm calls when the connection drops
        _def.OnVariableCacheCleared();
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        for (int i = 0; i <= FcuValueAnnouncer.SettleQuietDeliveries; i++)
            Batch();
        Assert.Empty(_speech.All);
        Deliver(alt, ("INI_ALTITUDE_DIAL", 13000));
        Batch();
        Assert.Equal(new[] { "Altitude 13000 feet" }, _speech.All);
    }

    // A flight load clears no cache and delivers only what changed, so there a window's words are kept: a side still on STD must be
    // known to be, or leaving it would say the passing 1013 again.
    [Fact]
    public void After_a_flight_load_leaving_std_is_still_said_once()
    {
        var cpt = Window("Captain baro");
        void Batch(int ms) { _now += ms; _def.OnContinuousBatchDelivered(1); }
        Deliver(cpt, CaptainQnh);
        Batch(1000);
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 3));
        Batch(1000);
        _def.OnSimContextReset();
        for (int i = 0; i <= FcuValueAnnouncer.SettleMaxDeliveries; i++)
            Batch(1000);
        _speech.All.Clear();
        Deliver(cpt, ("XMLVAR_Baro1_Mode", 0));
        Batch(0);
        Deliver(cpt, ("KOHLSMAN SETTING MB:1", 1020));
        Batch(3);
        for (int i = 0; i < 3; i++)
            Batch(1000);
        Assert.Equal(new[] { "Captain altimeter 1020 hectopascals" }, _speech.All);
    }

    // MSFSBA's own typed value is confirmed by its own sentence ("Altitude set ..."), never said again by the window.
    [Fact]
    public void A_typed_altitude_is_not_said_again_by_the_window()
    {
        var alt = Window("Altitude window");
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        BatchAfter(1000);
        _def.HandleUIVariableSet("A350_FCU_ALTITUDE_SET", 13000, _def.GetVariables()["A350_FCU_ALTITUDE_SET"], _sim, _speech);
        _speech.All.Clear();   // the typed path's own words, if any
        Deliver(alt, ("INI_ALTITUDE_DIAL", 13000));
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void A_flight_load_takes_the_new_flights_windows_as_their_baseline()
    {
        var alt = Window("Altitude window");
        Deliver(alt, ("INI_ALTITUDE_DIAL", 12000), ("INI_FCU_ALT_DOT", 0));
        BatchAfter(1000);
        _def.OnSimContextReset();
        Deliver(alt, ("INI_ALTITUDE_DIAL", 5000));
        BatchAfter(1000);
        Assert.Empty(_speech.All);
    }

    // ---- presses and steps ----

    [Fact]
    public void A_press_with_nothing_to_show_says_pressed()
    {
        // Said by the panel's own label (D5). The captain's chrono stands on "Warnings", both pilots' panel since 2026-12-21
        // ([A350-44]), where its label is its full name ("Chrono pressed" until then, on the captain's own panel).
        var chrono = Row("AIRLINER_FCU_CHRONO_LEFT", A350RowAction.Press);
        Press(chrono);
        Assert.Equal(new[] { "Captain chrono pressed" }, _speech.All);
        // On a pilot's own panel the label drops the side: the captain's seat nudge, on "Captain Seat".
        _speech.All.Clear();
        var nudge = Placement.RowsByPanel["Captain Seat"].Single(r => r.Name == "Captain seat forward (nudge)");
        Press(nudge);
        Assert.Equal(new[] { "Seat forward (nudge) pressed" }, _speech.All);   // not "Captain seat forward (nudge) pressed"
    }

    /// <summary>A row's label in its panel (D5): what a press on the main window's panel says it by.</summary>
    private string Label(string key) => _def.GetVariables()[key].LabelInPanel;

    [Fact]
    public void A_press_whose_label_shows_its_state_says_nothing()
    {
        Press(Row("AIRLINER_ELEC_EXT_1", A350RowAction.Press));      // its lights
        Press(Row("AIRLINER_FCU_HDG_KNOB_PUSH", A350RowAction.Press));     // its mode: the mode call-out's (F4)
        Assert.Empty(_speech.All);
    }

    // An encoder with a value line says the value its steps left, once a run of steps has settled: the value a sighted pilot
    // reads off the knob's scale, never each click. Said by the value line's label on its panel: on "Weather Radar", both pilots'
    // panel since 2026-12-21 ([A350-44]), with its pilot and without the panel's own words ([A350-47]; "Weather radar elevation: 3"
    // on the captain's own panel until then).
    [Fact]
    public void A_value_encoder_step_is_read_back_once_after_the_last_step()
    {
        var up = Row("AIRLINER_WXR_ELEV_LEFT", A350RowAction.Increase);
        string valueKey = A350Readouts.KeyFor(up.Control!);
        _cache[valueKey] = 1;
        Press(up);
        _now += 100;
        Press(up);
        Assert.Empty(_speech.All);
        BatchAfter(A350FcuCallouts.StepSettleMs - 200);
        Assert.Empty(_speech.All);   // too soon after the last step
        DeliverValue(valueKey, 3);
        BatchAfter(300);
        Assert.Equal(new[] { "Captain elevation: 3" }, _speech.All);
        BatchAfter(1000);
        Assert.Single(_speech.All);
        Press(Row("AIRLINER_WXR_ELEV_LEFT", A350RowAction.Decrease));
        DeliverValue(valueKey, 2);
        BatchAfter(A350FcuCallouts.StepSettleMs + 100);
        Assert.Equal("Captain elevation: 2", _speech.All[^1]);
    }

    private void DeliverValue(string key, double value)
    {
        _cache[key] = value;
        _def.ProcessSimVarUpdate(key, value, _speech);
    }

    // Review 2026-11-04 (definition E1): the A350 streams its rows in several batches, and the read-back went at the first batch end 400 ms
    // after the step, whichever batch: the knob's value rides another, so the value from before the step was said. It waits for the value
    // to arrive moved; a step at the knob's limit moves nothing, so after 1.5 s the value is said as it stands.
    [Fact]
    public void A_step_is_read_back_once_its_value_arrives_moved()
    {
        var up = Row("AIRLINER_WXR_ELEV_LEFT", A350RowAction.Increase);
        string valueKey = A350Readouts.KeyFor(up.Control!);
        const string name = "Captain elevation";   // the value line's label on "Weather Radar" ([A350-47])
        DeliverValue(valueKey, 1);
        Press(up);
        BatchAfter(A350FcuCallouts.StepSettleMs + 100);   // another batch's end: the value not yet delivered
        Assert.Empty(_speech.All);
        DeliverValue(valueKey, 1);                         // a sample from before the step
        BatchAfter(100);
        Assert.Empty(_speech.All);
        DeliverValue(valueKey, 2);
        BatchAfter(100);
        Assert.Equal(new[] { name + ": 2" }, _speech.All);
    }

    [Fact]
    public void A_step_at_the_knobs_limit_is_read_back_as_it_stands()
    {
        var up = Row("AIRLINER_WXR_ELEV_LEFT", A350RowAction.Increase);
        string valueKey = A350Readouts.KeyFor(up.Control!);
        DeliverValue(valueKey, 5);
        Press(up);
        BatchAfter(1000);
        Assert.Empty(_speech.All);
        BatchAfter(A350FcuCallouts.StepFallbackMs - 1000);
        Assert.Equal(new[] { "Captain elevation: 5" }, _speech.All);
    }

    [Theory]
    [InlineData("AIRLINER_CKPT_LT_DU_MASTER_BRT")]   // its variable is kept by nothing
    [InlineData("AIRLINER_ECAM_SD_KNOB")]
    [InlineData("AIRLINER_ECAM_SCROLL_L")]
    [InlineData("AIRLINER_ISIS_KNOB_2")]
    public void A_step_with_nothing_readable_says_pressed(string controlId)
    {
        var step = Row(controlId, A350RowAction.Increase);
        Press(step);
        Assert.Equal(new[] { Label(step.Key) + " pressed" }, _speech.All);
        BatchAfter(A350FcuCallouts.StepSettleMs + 100);
        Assert.Single(_speech.All);
    }
}
