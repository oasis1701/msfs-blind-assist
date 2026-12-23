using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-07 Task 10: the OIS window follows its display unit. While no screen shows a side's OIS the window withholds the page
/// and says why, with the cockpit's own key to bring it back where one exists (the gate's table, measured
/// live); on the center lower screen it reads the page with the place as its
/// first line. Run through the definition's own gate, fed from the variable cache and the units' states as the app feeds it.
/// </summary>
public class A350OisGateTests
{
    private const string Where = "On the center lower screen.";

    // The buttons' names, each its panel row's own (checked against the row in The_buttons_are_named_as_their_rows).
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["A350_DISPLAY_OIS_LEFT_PWR"] = "Captain outer display",
        ["A350_DISPLAY_OIS_RIGHT_PWR"] = "First officer outer display",
        ["A350_DISPLAY_PFDND_MFD_PWR"] = "Center lower display",
        ["A350_OIS_VIEW_OFFSIDE_LEFT"] = "Captain OIS view offside",
        ["A350_OIS_VIEW_OFFSIDE_RIGHT"] = "First officer OIS view offside",
        ["A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT"] = "Captain display cycle",
        ["A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT"] = "First officer display cycle",
    };

    private sealed class Rig
    {
        public readonly IniBuildsA350Definition Def;
        public readonly List<string> Sent = new();
        public readonly Dictionary<string, double> Cache = new(StringComparer.Ordinal);
        private readonly Func<EfbGate?>[] _gates;
        private readonly Func<string?>[] _wheres;

        public Rig()
        {
            Def = new IniBuildsA350Definition
            {
                CanLand = _ => true,
                Send = (_, rpn) => Sent.Add(rpn),
                Cached = (_, key) => Cache.TryGetValue(key, out var v) ? v : null,
                ReRead = (_, _) => { },
            };
            var sim = new SimConnectManager(IntPtr.Zero);
            Def.Attach(sim);
            var speech = new SpeechCapture();
            _gates = new[] { Def.EfbOisGate(false, sim, speech), Def.EfbOisGate(true, sim, speech) };
            _wheres = new[] { Def.EfbOisWhere(false, sim), Def.EfbOisWhere(true, sim) };
        }

        public EfbGate? Gate(bool firstOfficer) => _gates[firstOfficer ? 1 : 0]();
        public string? WhereLine(bool firstOfficer) => _wheres[firstOfficer ? 1 : 0]();

        /// <summary>Every place variable of both sides read 0, then <paramref name="set"/> ("OIS_L_POS=3, OUTER_L_VIS=1"; the names
        /// without their L:INI_DU_ prefix).</summary>
        public void Vars(string set = "")
        {
            foreach (var name in IniBuildsA350Definition.AllOisPlaceVars())
                Cache[Def.KeyForInput(name)] = 0;
            foreach (var pair in set.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var (name, value) = (pair.Split('=')[0], pair.Split('=')[1]);
                Cache[Def.KeyForInput("INI_DU_" + name)] = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>A reading of the six units: each On but those named ("OuterLeft=Off").</summary>
        public void Units(string set = "")
        {
            var states = Enum.GetValues<A350Unit>().ToDictionary(u => u, _ => A350UnitState.On);
            foreach (var pair in set.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                states[Enum.Parse<A350Unit>(pair.Split('=')[0])] = Enum.Parse<A350UnitState>(pair.Split('=')[1]);
            Def.UnitStates.Note(states.Select(s => new A350UnitFacts(0, (int)s.Key + 1, Code(s.Value), 9, 9, 0, 0)).ToList(), DateTime.UtcNow);
            Def.NoteUnitsRead();   // as the display service's reading does
        }

        private static int Code(A350UnitState state) => state switch
        {
            A350UnitState.Off => 0, A350UnitState.Starting => 1, A350UnitState.On => 2, A350UnitState.Failed => 3,
            _ => 99,
        };

        /// <summary>What a side's window does: "open", "open: &lt;where line&gt;", or "&lt;gate line&gt;" with " / &lt;button&gt;".</summary>
        public string Window(bool firstOfficer)
        {
            var gate = Gate(firstOfficer);
            if (gate == null) return WhereLine(firstOfficer) is { } where ? "open: " + where : "open";
            return gate.ButtonText is { } button ? gate.Said + " / " + button : gate.Said;
        }
    }

    private static string EventOf(string row) => "AIRLINER" + row["A350".Length..];

    [Fact]
    public void Before_the_units_were_read_the_gate_is_open()
    {
        // The variables say no screen shows either OIS, but the units were never read: open, no line.
        var rig = new Rig();
        rig.Vars("OUTER_L_VIS=1, OUTER_R_VIS=1, DISPLAY_CYCLE_AVAIL_L=1, VIEW_OFFSIDE_ON_RIGHT=1");
        Assert.Equal("open", rig.Window(false));
        Assert.Equal("open", rig.Window(true));

        // The units read, the variables never delivered: open.
        rig = new Rig();
        rig.Units("OuterLeft=Off, OuterRight=Off");
        Assert.Equal("open", rig.Window(false));
        Assert.Equal("open", rig.Window(true));

        // A variable a row needs never delivered: that row cannot close the gate.
        rig.Vars("OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1");
        rig.Units();
        rig.Cache.Remove(rig.Def.KeyForInput("INI_DU_VIEW_OFFSIDE_ON_LEFT"));
        Assert.Equal("open", rig.Window(false));
        rig.Vars("OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1");
        rig.Cache.Remove(rig.Def.KeyForInput("INI_DU_DISPLAY_CYCLE_AVAIL_L"));
        Assert.Equal("open", rig.Window(false));
        // The unit at the place not named by the reading: open.
        rig.Vars();
        rig.Def.UnitStates.Note(new List<A350UnitFacts> { new(0, 4, 2, 9, 9, 0, 0) }, DateTime.UtcNow);   // the center lower alone
        rig.Def.NoteUnitsRead();
        Assert.Equal("open", rig.Window(false));

        // The pure rule: each place variable unread leaves it open.
        A350UnitState? AllOff(A350Unit _) => A350UnitState.Off;
        Assert.Null(IniBuildsA350Definition.OisPlaceOf(false, new(null, 1, 1, 1), AllOff).Said);
        Assert.Null(IniBuildsA350Definition.OisPlaceOf(false, new(0, 1, 1, 1), _ => null).Said);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(-1)]
    public void An_unknown_place_leaves_the_gate_open_and_says_no_place(double pos)
    {
        var rig = new Rig();
        rig.Units("OuterLeft=Off, CenterLower=Off, OuterRight=Off");
        rig.Vars(FormattableString.Invariant($"OIS_L_POS={pos}, OIS_R_POS={pos}, OUTER_L_VIS=1, OUTER_R_VIS=1"));
        Assert.Equal("open", rig.Window(false));
        Assert.Equal("open", rig.Window(true));
        var place = IniBuildsA350Definition.OisPlaceOf(false, new(pos, 1, 1, 1), _ => A350UnitState.On);
        Assert.Equal(new IniBuildsA350Definition.OisPlace(null, null, null), place);
    }

    [Theory]
    [InlineData(false, "", "OuterLeft=Off", "A350_DISPLAY_OIS_LEFT_PWR")]
    [InlineData(true, "", "OuterRight=Off", "A350_DISPLAY_OIS_RIGHT_PWR")]
    [InlineData(false, "OIS_L_POS=3, OUTER_L_VIS=1", "CenterLower=Off", "A350_DISPLAY_PFDND_MFD_PWR")]
    [InlineData(true, "OIS_R_POS=3, OUTER_R_VIS=1", "CenterLower=Off", "A350_DISPLAY_PFDND_MFD_PWR")]
    public void A_screen_that_is_off_closes_the_gate_with_Screen_off_and_its_power_key(bool firstOfficer, string vars, string units, string row)
    {
        var rig = new Rig();
        rig.Vars(vars);
        rig.Units(units);
        var gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal("Screen off", gate!.Said);
        Assert.Equal(Names[row], gate.ButtonText);
        Assert.Null(rig.WhereLine(firstOfficer));

        // The button presses that one power key row once, through the definition's write path, armed as the window's echo.
        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Single(rig.Sent, rpn => rpn.Contains(EventOf(row), StringComparison.Ordinal));
        Assert.True(rig.Def.WindowEchoActive(row));
        // Nothing else of the panel was pressed.
        Assert.DoesNotContain(rig.Sent, rpn => Names.Keys.Where(k => k != row).Any(k => rpn.Contains(EventOf(k) + "_Set", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, "OIS_L_POS=3")]
    public void A_starting_screen_has_no_button(bool firstOfficer, string vars)
    {
        var rig = new Rig();
        rig.Vars(vars + ", OUTER_L_VIS=1, OUTER_R_VIS=1");
        rig.Units(vars.Length > 0 ? "CenterLower=Starting" : firstOfficer ? "OuterRight=Starting" : "OuterLeft=Starting");
        var gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal("Screen starting: its safety test takes up to 30 seconds", gate!.Said);
        Assert.Null(gate.ButtonText);
        Assert.Null(gate.Press);
        Assert.Equal(FbwEfbForm.GatePress.Ignore, FbwEfbForm.GatePressFor(gate, FbwEfbForm.GateButtonIdx));
        Assert.Single(FbwEfbForm.GateElements(gate));   // the line alone
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(true, "OIS_R_POS=3")]
    public void A_failed_screen_has_no_button(bool firstOfficer, string vars)
    {
        var rig = new Rig();
        rig.Vars(vars);
        rig.Units(vars.Length > 0 ? "CenterLower=Failed" : firstOfficer ? "OuterRight=Failed" : "OuterLeft=Failed");
        var gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal("Screen failed", gate!.Said);
        Assert.Null(gate.ButtonText);
        Assert.Null(gate.Press);
    }

    [Theory]
    [InlineData(false, "VIEW_OFFSIDE_ON_LEFT=1, OIS_R_OFFSIDE_VIS=1, OIS_ON_CENTER_INOP_R=1",
        "Not shown: this screen shows the first officer's OIS", "A350_OIS_VIEW_OFFSIDE_LEFT")]
    [InlineData(true, "VIEW_OFFSIDE_ON_RIGHT=1, OIS_L_OFFSIDE_VIS=1, OIS_ON_CENTER_INOP_L=1",
        "Not shown: this screen shows the captain's OIS", "A350_OIS_VIEW_OFFSIDE_RIGHT")]
    public void View_offside_withholds_the_pressing_sides_own_OIS(bool firstOfficer, string vars, string said, string row)
    {
        var rig = new Rig();
        rig.Vars(vars);
        rig.Units();
        var gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal(said, gate!.Said);
        Assert.Equal(Names[row], gate.ButtonText);
        // The other side's OIS is shown on two screens: its window stays open.
        Assert.Equal("open", rig.Window(!firstOfficer));

        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Single(rig.Sent, rpn => rpn.Contains(EventOf(row), StringComparison.Ordinal));
        Assert.True(rig.Def.WindowEchoActive(row));
    }

    [Theory]
    [InlineData(false, "OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1", "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT")]
    [InlineData(true, "OUTER_R_VIS=1, DISPLAY_CYCLE_AVAIL_R=1", "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT")]
    public void A_screen_showing_the_flight_displays_withholds_the_OIS(bool firstOfficer, string vars, string row)
    {
        var rig = new Rig();
        rig.Vars(vars);
        rig.Units();
        var gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal("Not shown: its screen shows the flight displays", gate!.Said);
        Assert.Equal(Names[row], gate.ButtonText);
        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Single(rig.Sent, rpn => rpn.Contains(EventOf(row), StringComparison.Ordinal));
        Assert.Equal("open", rig.Window(!firstOfficer));

        // DISPLAY CYCLE not available: the same sentence, no button (the key would do nothing).
        rig.Vars(vars.Split(',')[0]);
        gate = rig.Gate(firstOfficer);
        Assert.NotNull(gate);
        Assert.Equal("Not shown: its screen shows the flight displays", gate!.Said);
        Assert.Null(gate.ButtonText);
        Assert.Null(gate.Press);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_OIS_on_the_center_screen_says_where(bool firstOfficer)
    {
        var rig = new Rig();
        rig.Units();
        // OIS ON CENTER, as measured: the side's outer screen shows the flight displays meanwhile, which says nothing of the OIS.
        rig.Vars(firstOfficer ? "OIS_R_POS=3, OUTER_R_VIS=1, OIS_ON_CENTER_ON_R=1, DISPLAY_CYCLE_AVAIL_L=1"
                              : "OIS_L_POS=3, OUTER_L_VIS=1, OIS_ON_CENTER_ON_L=1, DISPLAY_CYCLE_AVAIL_R=1");
        Assert.Null(rig.Gate(firstOfficer));
        Assert.Equal("On the center lower screen.", rig.WhereLine(firstOfficer));
        Assert.Null(rig.WhereLine(!firstOfficer));   // the other side's at home: no line

        // At home: no line.
        rig.Vars();
        Assert.Null(rig.WhereLine(firstOfficer));

        // The shell puts the line first on the open page, the page's own elements after it unchanged.
        var page = new List<FbwEfbForm.EFBElement> { new() { Index = 0, AgentIdx = 3, Text = "FLT OPS MENU", Kind = "text" } };
        var shown = FbwEfbForm.WithWhereLine(page, Where);
        Assert.Equal(2, shown.Count);
        Assert.Equal("On the center lower screen.", shown[0].Text);
        Assert.Equal("status", shown[0].ControlType);
        Assert.False(shown[0].Clickable);
        Assert.Equal(FbwEfbForm.WhereLineIndex, shown[0].Index);
        Assert.Same(page[0], shown[1]);
        Assert.Same(page, FbwEfbForm.WithWhereLine(page, null));   // no line: the page as pushed
        Assert.Equal(Where, FbwEfbForm.ReadWhere(() => Where));
        Assert.Null(FbwEfbForm.ReadWhere(null));
        Assert.Null(FbwEfbForm.ReadWhere(() => throw new InvalidOperationException("boom")));   // a throwing line is no line
    }

    [Fact]
    public void The_order_of_the_rows_holds()
    {
        var rig = new Rig();
        // Off beats view offside beats flight displays.
        rig.Vars("VIEW_OFFSIDE_ON_LEFT=1, OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1");
        rig.Units("OuterLeft=Off");
        Assert.Equal("Screen off / " + Names["A350_DISPLAY_OIS_LEFT_PWR"], rig.Window(false));
        rig.Units();
        Assert.Equal("Not shown: this screen shows the first officer's OIS / " + Names["A350_OIS_VIEW_OFFSIDE_LEFT"], rig.Window(false));
        rig.Vars("OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1");
        Assert.Equal("Not shown: its screen shows the flight displays / " + Names["A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT"], rig.Window(false));
        rig.Vars();
        Assert.Equal("open", rig.Window(false));

        // Starting and failed beat view offside and flight displays too.
        rig.Vars("VIEW_OFFSIDE_ON_LEFT=1, OUTER_L_VIS=1, DISPLAY_CYCLE_AVAIL_L=1");
        rig.Units("OuterLeft=Starting");
        Assert.Equal("Screen starting: its safety test takes up to 30 seconds", rig.Window(false));
        rig.Units("OuterLeft=Failed");
        Assert.Equal("Screen failed", rig.Window(false));
        // An unknown place beats everything: open.
        rig.Vars("OIS_L_POS=1, VIEW_OFFSIDE_ON_LEFT=1, OUTER_L_VIS=1");
        Assert.Equal("open", rig.Window(false));
        // At the center lower unit the outer screen's variables are not read: the place line.
        rig.Units();
        rig.Vars("OIS_L_POS=3, VIEW_OFFSIDE_ON_LEFT=1, OUTER_L_VIS=1");
        Assert.Equal("open: " + Where, rig.Window(false));
    }

    // Each measured state of the screens, its variables exactly as
    // measured (a variable not named read 0) and its units' states, and what the captain's and the first officer's windows do.
    [Theory]
    [InlineData("At rest", "", "", "open", "open")]
    [InlineData("Captain's OIS ON CENTER", "OIS_L_POS=3, OUTER_L_VIS=1, OIS_ON_CENTER_ON_L=1, DISPLAY_CYCLE_AVAIL_R=1", "",
        "open: " + Where, "open")]
    [InlineData("... then the first officer's DISPLAY CYCLE",
        "OIS_L_POS=3, OUTER_L_VIS=1, OIS_ON_CENTER_ON_L=1, DISPLAY_CYCLE_AVAIL_R=1, OUTER_R_VIS=1", "",
        "open: " + Where, "Not shown: its screen shows the flight displays / First officer display cycle")]
    [InlineData("... DISPLAY CYCLE (first officer) again", "OIS_L_POS=3, OUTER_L_VIS=1, OIS_ON_CENTER_ON_L=1, DISPLAY_CYCLE_AVAIL_R=1", "",
        "open: " + Where, "open")]
    [InlineData("First officer's OIS ON CENTER", "OIS_R_POS=3, OUTER_R_VIS=1, OIS_ON_CENTER_ON_R=1, DISPLAY_CYCLE_AVAIL_L=1", "",
        "open", "open: " + Where)]
    [InlineData("... then the captain's DISPLAY CYCLE",
        "OIS_R_POS=3, OUTER_R_VIS=1, OIS_ON_CENTER_ON_R=1, DISPLAY_CYCLE_AVAIL_L=1, OUTER_L_VIS=1", "",
        "Not shown: its screen shows the flight displays / Captain display cycle", "open: " + Where)]
    [InlineData("... DISPLAY CYCLE (captain) again", "OIS_R_POS=3, OUTER_R_VIS=1, OIS_ON_CENTER_ON_R=1, DISPLAY_CYCLE_AVAIL_L=1", "",
        "open", "open: " + Where)]
    [InlineData("Both sides' OIS ON CENTER",
        "OIS_L_POS=3, OIS_R_POS=3, OUTER_L_VIS=1, OUTER_R_VIS=1, OIS_ON_CENTER_ON_L=1, OIS_ON_CENTER_ON_R=1, DISPLAY_CYCLE_AVAIL_L=1, DISPLAY_CYCLE_AVAIL_R=1",
        "", "open: " + Where, "open: " + Where)]
    [InlineData("Captain's VIEW OFFSIDE", "VIEW_OFFSIDE_ON_LEFT=1, OIS_R_OFFSIDE_VIS=1, OIS_ON_CENTER_INOP_R=1", "",
        "Not shown: this screen shows the first officer's OIS / Captain OIS view offside", "open")]
    [InlineData("First officer's VIEW OFFSIDE", "VIEW_OFFSIDE_ON_RIGHT=1, OIS_L_OFFSIDE_VIS=1, OIS_ON_CENTER_INOP_L=1", "",
        "open", "Not shown: this screen shows the captain's OIS / First officer OIS view offside")]
    [InlineData("Captain's outer unit switched off", "OUTER_L_VIS=1", "OuterLeft=Off", "Screen off / Captain outer display", "open")]
    [InlineData("... switched on again, first seconds", "OUTER_L_VIS=1", "OuterLeft=Starting",
        "Screen starting: its safety test takes up to 30 seconds", "open")]
    [InlineData("... 25 seconds later", "", "", "open", "open")]
    [InlineData("Captain's OIS ON CENTER, then the center lower unit switched off",
        "OUTER_L_VIS=1, OIS_ON_CENTER_INOP_L=1, OIS_ON_CENTER_INOP_R=1, DISPLAY_CYCLE_AVAIL_L=1, DISPLAY_CYCLE_AVAIL_R=1", "CenterLower=Off",
        "Not shown: its screen shows the flight displays / Captain display cycle", "open")]
    [InlineData("... the center lower unit on again, after its self test", "", "", "open", "open")]
    public void Each_measured_row_gives_both_windows_what_the_cockpit_shows(string state, string vars, string units, string captain, string firstOfficer)
    {
        var rig = new Rig();
        rig.Vars(vars);
        rig.Units(units);
        Assert.True(captain == rig.Window(false), $"{state}: the captain's window: expected \"{captain}\", got \"{rig.Window(false)}\"");
        Assert.True(firstOfficer == rig.Window(true), $"{state}: the first officer's window: expected \"{firstOfficer}\", got \"{rig.Window(true)}\"");
    }

    [Fact]
    public void The_sentences_hold_under_a_comma_decimal_culture()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var rig = new Rig();
            rig.Vars("OUTER_L_VIS=1");
            rig.Units("OuterLeft=Starting");
            Assert.Equal("Screen starting: its safety test takes up to 30 seconds", rig.Window(false));
            rig.Units();
            rig.Vars("OIS_L_POS=3");
            Assert.Equal("open: On the center lower screen.", rig.Window(false));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_buttons_are_named_as_their_rows()
    {
        // Every row a gate presses is a panel row of the aircraft, named as its panel row is (the window keeps the side, [A350-25]),
        // and is the unit's power key the units' map gives (A350UnitStates.PowerKeys).
        var vars = new IniBuildsA350Definition().GetVariables();
        foreach (var (row, name) in Names)
            Assert.Equal(name, vars[row].DisplayName);
        Assert.Equal(A350Unit.OuterLeft, A350UnitStates.PowerKeys["A350_DISPLAY_OIS_LEFT_PWR"]);
        Assert.Equal(A350Unit.OuterRight, A350UnitStates.PowerKeys["A350_DISPLAY_OIS_RIGHT_PWR"]);
        Assert.Equal(A350Unit.CenterLower, A350UnitStates.PowerKeys["A350_DISPLAY_PFDND_MFD_PWR"]);
        // No second spelling of a row's name in the gate's code: it looks the name up.
        string code = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft",
            "IniBuildsA350Definition.DisplayWindows.cs"));
        foreach (var name in Names.Values)
            Assert.DoesNotContain("\"" + name + "\"", code);
    }

    [Fact]
    public void The_place_variables_are_read_continuously_and_silently()
    {
        var def = new IniBuildsA350Definition();
        var vars = def.GetVariables();
        foreach (var name in IniBuildsA350Definition.AllOisPlaceVars())
        {
            string key = def.KeyForInput(name);
            var v = vars[key];
            Assert.Equal(name, v.Name);
            Assert.Equal(SimVarType.LVar, v.Type);
            Assert.Equal(UpdateFrequency.Continuous, v.UpdateFrequency);
            Assert.True(ContinuousBatchLayout.RidesBatch(v), name);   // in a continuous batch: no data definition of its own ([SIM-1])
            // A lamp already streams VIEW OFFSIDE's and DISPLAY CYCLE's (its own key, its own Ctrl+M row); the rest are this
            // window's alone, read silently: no Ctrl+M row that mutes nothing ([VAR-9]).
            bool lamp = name.Contains("VIEW_OFFSIDE_ON", StringComparison.Ordinal) || name.Contains("DISPLAY_CYCLE_AVAIL", StringComparison.Ordinal);
            Assert.Equal(lamp ? "lamp" : "own", key.StartsWith("A350_LT_", StringComparison.Ordinal) ? "lamp" : "own");
            if (!lamp) Assert.True(v.ExcludeFromMonitorManager, name);
        }
        // Every batched variable still fits the five batches SimConnectManager registers.
        int batched = vars.Values.Count(ContinuousBatchLayout.RidesBatch);
        Assert.True(batched <= 5 * ContinuousBatchLayout.BatchSize, $"{batched} batched variables");
    }

    [Fact]
    public void The_window_feeds_the_gate_and_the_where_line_on_both_sides()
    {
        string dialogs = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "MainForm.Dialogs.cs"));
        int start = dialogs.IndexOf("public void ShowA350OisDialog(bool firstOfficer)", StringComparison.Ordinal);
        int end = dialogs.IndexOf("public void ShowA350FapDialog()", start, StringComparison.Ordinal);
        string method = dialogs[start..end];
        Assert.Contains(".EfbOisGate(firstOfficer, simConnectManager, announcer)", method);
        Assert.Contains(".EfbOisWhere(firstOfficer, simConnectManager)", method);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(method, @"CoherentPmdgEfbClient\.ForA350Ois\("));   // one place builds both sides' clients
    }
}
