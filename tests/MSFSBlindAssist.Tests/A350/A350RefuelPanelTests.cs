using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;
using A350DrawCapture = MSFSBlindAssist.Aircraft.A350.Display.A350DrawCapture;
using A350RefuelDisplay = MSFSBlindAssist.Aircraft.A350.Display.A350RefuelDisplay;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The refuel panel under the fuselage (package 2.0.0). Its tooltips have no words: the position words are the panel's own
/// placards, matched to the switches' animations in the model; what each position does was measured live 2026-12-24.</summary>
public class A350RefuelPanelTests
{
    private const string Panel = "Refuel";
    private const string Switch = "INI_REFUEL_PANEL_PRESELECT_SW";
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());

    private readonly IniBuildsA350Definition _def;
    private readonly SpeechCapture _speech = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly Dictionary<string, double> _cache = new();
    private readonly List<string> _sent = new();

    public A350RefuelPanelTests()
    {
        _def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            Send = (_, rpn) => _sent.Add(rpn),
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
        };
        _def.Attach(_sim);
    }

    private bool Set(string key, double value) => _def.HandleUIVariableSet(key, value, _def.GetVariables()[key], _sim, _speech);

    private static string Words(string name)
    {
        var row = Placement.RowsByPanel[Panel].Single(r => r.Name == name);
        return string.Join(", ", row.Positions.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}"));
    }

    private string Shown(string key, double value)
    {
        Assert.True(_def.TryGetDisplayOverride(key, value, out var text));
        return text;
    }

    private string State(string key)
    {
        Assert.True(_def.TryDescribeControlState(key, out var text));
        return text;
    }

    [Fact]
    public void Its_rows_stand_as_a_refueling_is_worked()
    {
        Assert.Equal("Exterior", Placement.Structure.Single(s => s.Value.Contains(Panel)).Key);
        Assert.Equal(new[]
        {
            "Refuel panel power supply guard", "Refuel panel power supply", "Refuel panel mode",
            "Preselected quantity increase", "Preselected quantity decrease",
            "Left wing refuel valve", "Center refuel valve", "Right wing refuel valve",
            "Refuel shutoff test guard", "Refuel shutoff test",
        }, Placement.RowsByPanel[Panel].Select(r => r.Name));
    }

    [Fact]
    public void Each_position_has_its_placards_word()
    {
        Assert.Equal("0 XFR, 1 Defuel, 2 Manual refuel, 3 Off, 4 Auto refuel", Words("Refuel panel mode"));
        Assert.Equal("0 Normal, 1 Battery", Words("Refuel panel power supply"));
        foreach (string valve in new[] { "Left wing refuel valve", "Center refuel valve", "Right wing refuel valve" })
            Assert.Equal("0 Shut, 1 Open", Words(valve));
        foreach (string guard in new[] { "Refuel panel power supply guard", "Refuel shutoff test guard" })
            Assert.Equal("0 Closed, 1 Open", Words(guard));
    }

    [Theory]
    [InlineData("A350_FUEL_PANEL_MODE_SELECT", 3, 4, "4 (>B:AIRLINER_FUEL_PANEL_MODE_SELECT_Set)")]
    [InlineData("A350_FUEL_PANEL_L", 0, 1, "1 (>B:AIRLINER_FUEL_PANEL_L_Set)")]
    [InlineData("A350_FUEL_PANEL_POWER_SUPPLY", 0, 1, "1 (>B:AIRLINER_FUEL_PANEL_POWER_SUPPLY_Set)")]
    [InlineData("A350_FUEL_PANEL_SHUTOFF_TEST_GUARD", 0, 1, "1 (>B:AIRLINER_FUEL_PANEL_SHUTOFF_TEST_GUARD_Set)")]
    public void A_pick_fires_the_controls_own_event(string key, double now, double pick, string rpn)
    {
        _cache[key] = now;
        Assert.True(Set(key, pick));
        Assert.Equal(new[] { rpn }, _sent);
    }

    /// <summary>The preselect switch runs for as long as it is held (100 kg every tenth of a second, then 1000 kg), so the pilot holds
    /// it and lets it go, as every held button; MSFSBA never times it.</summary>
    [Theory]
    [InlineData("A350_REFUEL_PRESELECT_INCREASE", 2)]
    [InlineData("A350_REFUEL_PRESELECT_DECREASE", 0)]
    public void The_preselect_switch_is_held_until_pressed_again(string key, double side)
    {
        string sw = _def.KeyForInput(Switch);
        _cache[sw] = 1;
        Assert.Equal("Not pressed", State(key));
        Set(key, 1);
        string hold = $"{side} (>B:AIRLINER_FUEL_PANEL_PRESELECT_Set)", release = "1 (>B:AIRLINER_FUEL_PANEL_PRESELECT_Set)";
        Assert.Equal(new[] { hold }, _sent);
        _cache[sw] = side;
        Assert.Equal("Pressed", State(key));
        Set(key, 1);
        Assert.Equal(new[] { hold, release }, _sent);
    }

    [Fact]
    public void A_preselect_press_inside_the_cache_lag_lets_go_and_leaving_the_aircraft_does_too()
    {
        _cache[_def.KeyForInput(Switch)] = 1;
        const string Down = "0 (>B:AIRLINER_FUEL_PANEL_PRESELECT_Set)", Rest = "1 (>B:AIRLINER_FUEL_PANEL_PRESELECT_Set)";
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);   // the cache still says rest
        Assert.Equal(new[] { Down, Rest }, _sent);
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        _def.Dispose();
        Assert.Equal(new[] { Down, Rest, Down, Rest }, _sent);
    }

    /// <summary>One switch, two buttons: held up it is not held down, and the other button's press swings it over.</summary>
    [Fact]
    public void The_other_preselect_button_swings_the_switch_over()
    {
        _cache[_def.KeyForInput(Switch)] = 2;
        Assert.Equal("Not pressed", State("A350_REFUEL_PRESELECT_DECREASE"));
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        Assert.Equal(new[] { "0 (>B:AIRLINER_FUEL_PANEL_PRESELECT_Set)" }, _sent);
    }

    [Fact]
    public void The_shutoff_test_is_held_and_its_label_says_its_two_lights()
    {
        const string Test = "A350_FUEL_PANEL_SHUTOFF_TEST", Overflow = "A350_LT_REFUEL_PANEL_OVERFLOW", Fault = "A350_LT_REFUEL_PANEL_FAULT";
        string held = _def.KeyForInput("INI_REFUEL_PANEL_SHUTOFF_TEST");
        (_cache[held], _cache[Overflow], _cache[Fault]) = (0, 0, 0);
        Assert.Equal("Not pressed, light off", State(Test));
        Set(Test, 1);
        Assert.Equal(new[] { "2 (>B:AIRLINER_FUEL_PANEL_SHUTOFF_TEST_Set)" }, _sent);
        (_cache[held], _cache[Overflow], _cache[Fault]) = (1, 1, 1);
        Assert.Equal("Pressed, Refuel fault and Refuel overflow", State(Test));
        Set(Test, 1);
        Assert.Equal("0 (>B:AIRLINER_FUEL_PANEL_SHUTOFF_TEST_Set)", _sent[^1]);
    }

    /// <summary>Each light has a status line and a Ctrl+M row. A HI LVL light is lit as the model lights it: its variable, the panel's
    /// door open and the lights powered.</summary>
    [Theory]
    [InlineData("A350_LT_REFUEL_PANEL_L", "Left wing HI LVL light", "INI_REFUEL_PANEL_L_LT", true)]
    [InlineData("A350_LT_REFUEL_PANEL_CTR", "Center HI LVL light", "INI_REFUEL_PANEL_CTR_LT", true)]
    [InlineData("A350_LT_REFUEL_PANEL_R", "Right wing HI LVL light", "INI_REFUEL_PANEL_R_LT", true)]
    [InlineData("A350_LT_REFUEL_PANEL_OVERFLOW", "Refuel overflow light", "INI_REFUEL_PANEL_OVERFLOW_LT", false)]
    [InlineData("A350_LT_REFUEL_PANEL_FAULT", "Refuel fault light", "INI_REFUEL_PANEL_FAULT_LT", false)]
    public void Each_light_is_a_status_line_and_a_monitor_row(string key, string name, string var, bool behindTheDoor)
    {
        Assert.Contains(key, _def.GetPanelDisplayVariables()[Panel]);
        var def = _def.GetVariables()[key];
        Assert.Equal((name, var, false), (def.DisplayName, def.Name, def.ExcludeFromMonitorManager));
        const string Door = "A350_IN_INI_Refuel_Door";
        (_cache[key], _cache[A350PanelLamps.AcPowerKey], _cache[Door]) = (1, 1, 1);
        Assert.Equal("On", Shown(key, 1));
        _cache[Door] = 0;
        Assert.Equal(behindTheDoor ? "Off" : "On", Shown(key, 1));
    }

    [Theory]
    [InlineData("A350_STAT_REFUEL_DOOR", 1, "Open")]
    [InlineData("A350_STAT_REFUEL_DOOR", 0, "Closed")]
    [InlineData("A350_STAT_REFUEL_MODE", 0, "Off")]
    [InlineData("A350_STAT_REFUEL_MODE", 1, "Auto refuel")]
    [InlineData("A350_STAT_REFUEL_MODE", 2, "Manual refuel")]
    [InlineData("A350_STAT_REFUEL_IN_PROGRESS", 1, "In progress")]
    [InlineData("A350_STAT_REFUEL_IN_PROGRESS", 0, "Not in progress")]
    public void A_status_line_says_its_state(string key, double value, string text)
    {
        Assert.Contains(key, _def.GetPanelDisplayVariables()[Panel]);
        Assert.True(_def.GetVariables()[key].ExcludeFromMonitorManager);
        Assert.Equal(text, Shown(key, value));
    }

    /// <summary>The tanks' variables are kilograms; the lines follow the aircraft's own unit setting (INI_IS_METRIC, 1 kilograms), as its
    /// SD does. The center is the aircraft's two center tanks together, as the panel's own display adds them.</summary>
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void Quantities_are_in_the_aircrafts_unit(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            string metric = _def.KeyForInput("INI_IS_METRIC");
            Assert.Equal("--", Shown("A350_STAT_REFUEL_LEFT", 12345.6));   // the unit is not read yet: never a number without one
            _cache[metric] = 1;
            _cache[_def.KeyForInput("INI_FUEL_WEIGHT_CENTER2")] = 500;
            Assert.Equal("12346 kilograms", Shown("A350_STAT_REFUEL_LEFT", 12345.6));
            Assert.Equal("1500 kilograms", Shown("A350_STAT_REFUEL_CENTER", 1000));
            _cache[metric] = 0;
            Assert.Equal("2205 pounds", Shown("A350_STAT_REFUEL_RIGHT", 1000));
            Assert.Equal("22046 pounds", Shown("A350_STAT_REFUEL_TOTAL", 10000));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
        var total = _def.GetVariables()["A350_STAT_REFUEL_TOTAL"];
        Assert.Equal(("FUEL TOTAL QUANTITY WEIGHT", SimVarType.SimVar, "kilograms"), (total.Name, total.Type, total.Units));
    }

    [Fact]
    public void The_status_display_reads_the_lights_then_the_refueling_then_the_tanks()
    {
        var vars = _def.GetVariables();
        Assert.Equal(new[]
        {
            "Left wing HI LVL light", "Center HI LVL light", "Right wing HI LVL light", "Refuel overflow light", "Refuel fault light",
            "Door of the refuel panel", "Refueling mode in force", "Refueling", "Preselected quantity",
            "Left wing fuel", "Center fuel", "Right wing fuel", "Total fuel",
        }, _def.GetPanelDisplayVariables()[Panel].Select(k => vars[k].DisplayName));
    }

    private static A350DrawCapture Drawn(string fixture) => A350Fixtures.Capture(fixture + ".json");

    // Live 2026-12-25 at OMDB, after a refueling had been started once in the flight.
    [Fact]
    public void Its_display_reads_the_tanks_the_totals_and_the_mode()
    {
        Assert.Equal(new[]
        {
            "Left tank: 7400 kg, green", "Center tank: 180 kg, green", "Right tank: 8200 kg, green",
            "Fuel aboard: 15800 kg, green", "Preselected quantity: 58200 kg, green", "MODE OFF, green",
        }, A350RefuelDisplay.Read(Drawn("v2_refuel_preselect")));
        Assert.Equal(new[] { "Shutoff test: every figure lit, green" }, A350RefuelDisplay.Read(Drawn("v2_refuel_test")));
        Assert.Null(A350RefuelDisplay.PreselectedKilograms(Drawn("v2_refuel_test")));
    }

    // Live 2026-12-25 at OTHH while fuel flowed, the panel's door held shut by GSX. The bar turning behind the mode is not read.
    [Fact]
    public void Its_display_reads_while_fuel_flows()
    {
        Assert.Equal(new[]
        {
            "Left tank: 3360 kg, green", "Center tank: 0 kg, green", "Right tank: 4200 kg, green",
            "Fuel aboard: 7500 kg, green", "Preselected quantity: 0 kg, green", "MAN REFUEL, green",
        }, A350RefuelDisplay.Read(Drawn("v2_refuel_flow_manual")));
        Assert.Equal(new[]
        {
            "Left tank: 4160 kg, green", "Center tank: 0 kg, green", "Right tank: 4980 kg, green",
            "Fuel aboard: 9100 kg, green", "Preselected quantity: 11300 kg, green", "AUTO REFUEL, green",
        }, A350RefuelDisplay.Read(Drawn("v2_refuel_flow_auto")));
    }

    // The same display before any refueling, its door open and its power on: one black fill. A blank screen with a reason, never "Dark".
    [Fact]
    public void Its_display_is_blank_until_a_refueling_was_started()
    {
        var blank = Drawn("v2_refuel_on");
        Assert.Equal(new[] { "Refuel panel display: blank. Cannot be read until Auto or Manual refuel has been chosen once." }, A350RefuelDisplay.Read(blank));
        Assert.False(IniBuildsA350Definition.DrewDark(A350DarkTests.Panel("Refuel panel display"), blank));
    }

    [Theory]
    [InlineData(1, 1, "58200 kilograms")]
    [InlineData(2, 1, "Increasing, 58200 kilograms")]
    [InlineData(0, 0, "Decreasing, 128309 pounds")]
    public async Task The_preselected_quantity_is_the_displays_in_the_aircrafts_unit(double held, double metric, string said)
    {
        _cache[_def.KeyForInput("INI_IS_METRIC")] = metric;
        await A350DarkTests.Fed(_ => null, (g, _) => g == "REFUEL_PANEL" ? Drawn("v2_refuel_preselect") : null, _def);
        Assert.Equal(said, Shown(IniBuildsA350Definition.RefuelPreselectedKey, held));
    }

    /// <summary>Each reason in its own words: a figure missing for another cause must not send the pilot to the mode selector.</summary>
    [Theory]
    [InlineData("v2_refuel_on", 1, "Cannot be read until Auto or Manual refuel has been chosen once")]
    [InlineData("v2_refuel_on", 2, "Increasing, cannot be read until Auto or Manual refuel has been chosen once")]
    [InlineData("v2_refuel_test", 1, "Not shown during the shutoff test")]
    [InlineData("v2_refuel_preselect", 1, "Not available yet")]   // the aircraft's unit is not read yet
    [InlineData(null, 0, "Decreasing, the A350 displays are not available yet.")]
    public async Task A_missing_preselected_quantity_says_why(string? fixture, double held, string said)
    {
        await A350DarkTests.Fed(_ => null, (g, _) => g == "REFUEL_PANEL" && fixture != null ? Drawn(fixture) : null, _def);
        Assert.Equal(said, Shown(IniBuildsA350Definition.RefuelPreselectedKey, held));
    }

    [Theory]
    [InlineData("Cannot be read", "cannot be read")]
    [InlineData("A350 displays not available: wrong version", "A350 displays not available: wrong version")]
    [InlineData("58200 kilograms", "58200 kilograms")]
    public void A_name_keeps_its_capital_after_the_comma(string words, string after) =>
        Assert.Equal(after, IniBuildsA350Definition.GoingOn(words));

    // Review 2026-12-25: the guard asked only whether the same button was held, so the figure was said while the other one ran it down.
    [Fact]
    public void Working_the_switch_again_leaves_the_quantity_to_the_later_let_go()
    {
        _cache[_def.KeyForInput("INI_IS_METRIC")] = 1;
        _cache[_def.KeyForInput(Switch)] = 1;
        var waits = new Queue<TaskCompletionSource>();
        _def.Delay = _ => { var w = new TaskCompletionSource(); waits.Enqueue(w); return w.Task; };
        _def.DrawRefuelDisplay = () => Task.FromResult<A350DrawCapture?>(Drawn("v2_refuel_preselect"));
        Set("A350_REFUEL_PRESELECT_INCREASE", 1);
        Set("A350_REFUEL_PRESELECT_INCREASE", 1);
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        waits.Dequeue().SetResult();
        Assert.Empty(_speech.All);
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        waits.Dequeue().SetResult();
        Assert.Equal(new[] { "Preselected quantity: 58200 kilograms" }, _speech.All);
    }

    [Fact]
    public void Letting_the_preselect_switch_go_says_the_quantity_it_stopped_at()
    {
        _cache[_def.KeyForInput("INI_IS_METRIC")] = 1;
        _cache[_def.KeyForInput(Switch)] = 1;
        _def.Delay = _ => Task.CompletedTask;
        _def.DrawRefuelDisplay = () => Task.FromResult<A350DrawCapture?>(Drawn("v2_refuel_preselect"));
        Set("A350_REFUEL_PRESELECT_INCREASE", 1);
        Assert.Empty(_speech.All);
        Set("A350_REFUEL_PRESELECT_INCREASE", 1);
        Assert.Equal(new[] { "Preselected quantity: 58200 kilograms" }, _speech.All);
        _def.DrawRefuelDisplay = () => Task.FromResult<A350DrawCapture?>(Drawn("v2_refuel_on"));   // blank: the status line says why
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        Set("A350_REFUEL_PRESELECT_DECREASE", 1);
        Assert.Single(_speech.All);
    }
}
