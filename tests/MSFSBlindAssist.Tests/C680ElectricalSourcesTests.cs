using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Sovereign+ electrical rows per simulator (<see cref="C680ElectricalSources"/>). MSFS 2024 keeps
/// upstream PR #233's rows exactly; MSFS 2020 reads the sources measured there on 2026-12-03, because
/// it refuses LINE CONNECTION ON, ELECTRICAL GENERATOR VOLTAGE and ELECTRICAL GENERATOR AMPS.
/// </summary>
public class C680ElectricalSourcesTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    // The names MSFS 2020 answered NAME_UNRECOGNIZED for (measured 2026-12-03, package 1.0.7).
    private static readonly string[] RefusedBy2020 = { "LINE CONNECTION ON", "ELECTRICAL GENERATOR VOLTAGE", "ELECTRICAL GENERATOR AMPS" };

    [Theory]
    [InlineData("FS2020", C680Sim.Fs2020)]
    [InlineData("FS2024", C680Sim.Fs2024)]
    [InlineData("Unknown", C680Sim.Fs2024)]
    [InlineData(null, C680Sim.Fs2024)]
    public void SimComesFromTheDetectedVersion(string? detected, C680Sim expected)
        => Assert.Equal(expected, C680ElectricalSources.SimFrom(detected));

    [Fact]
    public void Msfs2024KeepsThePrsElectricalRows()
    {
        var expected = new[]
        {
            "C680_BATT_L_V", "C680_BATT_R_V",
            "C680_GEN_L_ON", "C680_GEN_L_V", "C680_GEN_L_A", "C680_GEN_R_ON", "C680_GEN_R_V", "C680_GEN_R_A", "C680_APU_V", "C680_APU_A",
            "C680_EXT_PWR_AVAIL", "C680_EXT_PWR_ON", "C680_EXT_PWR_V", "C680_BUS_TIE_CONN", "C680_AVN_POWER",
            "C680_STBY_LED_G", "C680_STBY_LED_A"
        };
        Assert.Equal(expected, C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024));
    }

    [Fact]
    public void Msfs2024KeepsThePrsApuRows()
        => Assert.Equal(new[] { "C680_APU_RPM", "C680_APU_GEN_ON", "C680_APU_FIRE" },
            C680ElectricalSources.Keys(C680ElectricalSources.Apu, C680Sim.Fs2024));

    // The APU Bleed row read L:ELECTRICAL_APU_Bleed, which nothing writes (it stayed Closed with the valve open): removed.
    [Fact]
    public void ThereIsNoApuBleedValveRow()
    {
        Assert.False(Vars.ContainsKey("C680_APU_BLEED_ON"));
        Assert.DoesNotContain(Vars.Values, d => d.Name == "ELECTRICAL_APU_Bleed");
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.DoesNotContain("C680_APU_BLEED_ON", C680ElectricalSources.Keys(C680ElectricalSources.Apu, sim));
    }

    [Fact]
    public void Msfs2024RowsKeepTheirMeasuredNames()
    {
        Assert.Equal("LINE CONNECTION ON:409", Vars["C680_GEN_L_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:86", Vars["C680_GEN_R_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:639", Vars["C680_APU_GEN_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:637", Vars["C680_EXT_PWR_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:473", Vars["C680_BUS_TIE_CONN"].Name);
        Assert.Equal("ELECTRICAL GENERATOR VOLTAGE:3", Vars["C680_APU_V"].Name);
        Assert.Equal("ELECTRICAL GENERATOR AMPS:3", Vars["C680_APU_A"].Name);
        Assert.True(Vars["C680_EXT_PWR_ON"].ExcludeFromBatch);
    }

    [Fact]
    public void Msfs2020ShowsNoNameItRefuses()
    {
        foreach (var rows in new[] { C680ElectricalSources.Electrical, C680ElectricalSources.Apu })
            foreach (var key in C680ElectricalSources.Keys(rows, C680Sim.Fs2020))
                Assert.DoesNotContain(RefusedBy2020, n => Vars[key].Name.StartsWith(n, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("C680_GEN_L_ON_FS2020", "SW_SOV_L_ELEC_BUS_TO_GEN", SimVarType.LVar)]
    [InlineData("C680_GEN_R_ON_FS2020", "SW_SOV_R_ELEC_BUS_TO_R_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_APU_GEN_ON_FS2020", "SW_SOV_APU_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_EXT_PWR_ON_FS2020", "SW_SOV_EXT_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_BUS_TIE_CONN_FS2020", "SW_SOV_BUS_TIE_CONN", SimVarType.LVar)]
    [InlineData("C680_GEN_L_V_FS2020", "ELECTRICAL GENALT BUS VOLTAGE:1", SimVarType.SimVar)]
    [InlineData("C680_GEN_R_A_FS2020", "ELECTRICAL GENALT BUS AMPS:2", SimVarType.SimVar)]
    [InlineData("C680_APU_V_FS2020", "ELECTRICAL GENALT BUS VOLTAGE:3", SimVarType.SimVar)]
    [InlineData("C680_APU_A_FS2020", "ELECTRICAL GENALT BUS AMPS:3", SimVarType.SimVar)]
    [InlineData("C680_BATT_L_A_FS2020", "SW_SOV_ELECTRICAL_BATT_L_AMPS", SimVarType.LVar)]
    // The EIS's BATT V (the battery's bus while connected): the stock ELECTRICAL BATTERY VOLTAGE:n read 20.4 V against its 28.5 (2026-12-14).
    [InlineData("C680_BATT_L_V_FS2020", "SW_SOV_ELECTRICAL_BATT_L_VOLTS", SimVarType.LVar)]
    [InlineData("C680_BATT_R_V_FS2020", "SW_SOV_ELECTRICAL_BATT_R_VOLTS", SimVarType.LVar)]
    [InlineData("C680_BUS_L_ELEC_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:6", SimVarType.SimVar)]
    [InlineData("C680_BUS_R_EMER_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:13", SimVarType.SimVar)]
    [InlineData("C680_BUS_R_AVN_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:4", SimVarType.SimVar)]
    public void Msfs2020ReadsTheMeasuredSources(string key, string name, SimVarType type)
    {
        Assert.Equal(name, Vars[key].Name);
        Assert.Equal(type, Vars[key].Type);
    }

    [Fact]
    public void Msfs2020RowsReadLikeTheir2024Counterparts()
    {
        foreach (var row in C680ElectricalSources.Electrical.Concat(C680ElectricalSources.Apu))
        {
            if (row.Fs2024 == null || row.Fs2020 == null || row.Fs2024 == row.Fs2020) continue;
            var a = Vars[row.Fs2024]; var b = Vars[row.Fs2020];
            Assert.Equal(a.DisplayName, b.DisplayName);
            Assert.Equal(a.ValueDescriptions, b.ValueDescriptions);
        }
    }

    [Fact]
    public void Msfs2020OnlyRowsNeverJoinTheBatch()
    {
        foreach (var key in C680ElectricalSources.Fs2020OnlyKeys)
        {
            var d = Vars[key];
            Assert.Equal(UpdateFrequency.OnRequest, d.UpdateFrequency);
            Assert.False(d.IsAnnounced);
            Assert.True(d.RenderAsReadOnlyStatus);
        }
    }

    [Fact]
    public void EveryMappedKeyIsAVariable()
    {
        foreach (var row in C680ElectricalSources.Electrical.Concat(C680ElectricalSources.Apu))
            foreach (var key in new[] { row.Fs2024, row.Fs2020 }.OfType<string>())
                Assert.True(Vars.ContainsKey(key), key);
    }

    [Fact]
    public void Msfs2020ShowsBusesAndBatteryAmps()
    {
        var shown = C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020);
        foreach (var key in new[] { "C680_BATT_L_A_FS2020", "C680_BATT_R_A_FS2020", "C680_BUS_L_ELEC_V_FS2020", "C680_BUS_R_ELEC_V_FS2020",
                     "C680_BUS_L_EMER_V_FS2020", "C680_BUS_R_EMER_V_FS2020", "C680_BUS_L_AVN_V_FS2020", "C680_BUS_R_AVN_V_FS2020" })
            Assert.Contains(key, shown);
        Assert.Equal(shown.Count, shown.Select(k => Vars[k].DisplayName).Distinct().Count());
    }

    [Fact]
    public void ADefinitionNotYetStartedShowsThe2024Rows()
        => Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024),
            new SkywardC680Definition().GetPanelDisplayVariables()["Electrical"]);

    // SwitchAircraft attaches the sim source before its re-registration pump builds MainForm's
    // display-list cache; Start() came too late, and a switch on 2020 cached the 2024 rows.
    [Fact]
    public void AnAttachedDefinitionShowsTheRunningSimsRowsBeforeStart()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2020");
        var panels = def.GetPanelDisplayVariables();
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020), panels["Electrical"]);
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Apu, C680Sim.Fs2020), panels["APU"]);
    }

    // ---- Controls whose state differs by simulator (measured on 2020 2026-12-05, package 1.0.7)

    [Theory]
    [InlineData("C680_RUN_L_FS2020", "SW_SOV_ENGINE_RUN:1", "Left RUN/STOP", "Stop", "Run")]
    [InlineData("C680_RUN_R_FS2020", "SW_SOV_ENGINE_RUN:2", "Right RUN/STOP", "Stop", "Run")]
    [InlineData("C680_GEN_L_FS2020", "SW_SOV_L_ELEC_BUS_TO_GEN", "Left GEN Switch, line state", "Off line", "On line")]
    [InlineData("C680_GEN_R_FS2020", "SW_SOV_R_ELEC_BUS_TO_R_GEN_CONN", "Right GEN Switch, line state", "Off line", "On line")]
    [InlineData("C680_APU_GEN_FS2020", "SW_SOV_APU_GEN_CONN", "APU GEN Switch, line state", "Off line", "On line")]
    public void Msfs2020ControlsReadTheRealState(string key, string lvar, string display, string at0, string at1)
    {
        var d = Vars[key];
        Assert.Equal(lvar, d.Name);
        Assert.Equal(SimVarType.LVar, d.Type);
        Assert.Equal(display, d.DisplayName);
        Assert.Equal(new Dictionary<double, string> { [0] = at0, [1] = at1 }, d.ValueDescriptions);
        Assert.Null(d.ValueToDescriptionKey);   // 0/1 as read: never a raw percent spoken ("100.0")
        Assert.Equal(UpdateFrequency.Continuous, d.UpdateFrequency);
        Assert.True(d.IsAnnounced);
        Assert.True(d.ExcludeFromBatch);   // off the shared batch, as every 2020-only key
        Assert.False(d.RenderAsReadOnlyStatus);
    }

    [Fact]
    public void Msfs2024ControlsKeepTheirSources()
    {
        Assert.Equal("GENERAL ENG MIXTURE LEVER POSITION:1", Vars["C680_RUN_L"].Name);
        Assert.Equal("GENERAL ENG MIXTURE LEVER POSITION:2", Vars["C680_RUN_R"].Name);
        Assert.Equal(C680SwitchMirror.GenLeft, Vars["C680_GEN_L"].Name);
        Assert.Equal(C680SwitchMirror.GenRight, Vars["C680_GEN_R"].Name);
        Assert.Equal(C680SwitchMirror.ApuGen, Vars["C680_APU_GEN"].Name);
        Assert.Equal(new[] { "On", "Off", "Reset" }, Vars["C680_GEN_L"].ValueDescriptions!.OrderBy(p => p.Key).Select(p => p.Value));
        Assert.Equal("XMLVAR_BatterySTBY_SwitchState", Vars["C680_STBY_PWR"].Name);   // both simulators: the template's position var
    }

    [Fact]
    public void EachPerSimControlSitsBesideItsCounterpart()
    {
        var controls = new SkywardC680Definition().GetPanelControls();
        foreach (var row in C680ElectricalSources.Switches)
        {
            Assert.Equal(C680ElectricalSources.Fs2020Key(row.Fs2024!), row.Fs2020);
            // A latching push (RUN/STOP) is one button in both simulators, reading the running one's row: neither row is listed.
            if (C680Pushes.ByState(row.Fs2024!) is { } push)
            {
                Assert.Contains(controls, p => p.Value.Contains(push.Key));
                Assert.DoesNotContain(controls, p => p.Value.Contains(row.Fs2024!) || p.Value.Contains(row.Fs2020!));
                continue;
            }
            var panel = controls.Single(p => p.Value.Contains(row.Fs2024!)).Value;
            Assert.Equal(panel.IndexOf(row.Fs2024!) + 1, panel.IndexOf(row.Fs2020!));
        }
    }

    [Theory]
    [InlineData("C680_RUN_L", true, false)]
    [InlineData("C680_RUN_L_FS2020", false, true)]
    [InlineData("C680_GEN_R", true, false)]
    [InlineData("C680_GEN_R_FS2020", false, true)]
    [InlineData("C680_APU_GEN_FS2020", false, true)]
    [InlineData("C680_STBY_PWR", true, true)]
    [InlineData("C680_STARTER_L", true, true)]
    public void EachSimulatorShowsItsOwnControl(string key, bool on2024, bool on2020)
    {
        Assert.Equal(on2024, C680ElectricalSources.IsShownIn(key, C680Sim.Fs2024));
        Assert.Equal(on2020, C680ElectricalSources.IsShownIn(key, C680Sim.Fs2020));
    }

    [Fact]
    public void ThePanelShowsTheRunningSimsControlsUnknownAs2024()
    {
        string? sim = "Unknown";
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        Assert.True(def.IsPanelControlVisible("C680_GEN_L", null));
        Assert.False(def.IsPanelControlVisible("C680_GEN_L_FS2020", null));
        sim = "FS2020";
        Assert.False(def.IsPanelControlVisible("C680_GEN_L", null));
        Assert.True(def.IsPanelControlVisible("C680_GEN_L_FS2020", null));
        Assert.False(def.IsPanelControlVisible("C680_RUN_R", null));
        Assert.True(def.IsPanelControlVisible("C680_RUN_R_FS2020", null));
    }

    [Fact]
    public void CtrlMListsOnlyTheRunningSimsControls()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2020");
        var rows = def.MonitorVariables();
        Assert.Contains("C680_RUN_L_FS2020", rows.Keys);
        Assert.DoesNotContain("C680_RUN_L", rows.Keys);
        Assert.Contains("C680_STARTER_L_ON", rows.Keys);
        def.AttachSimVersion(() => "FS2024");
        Assert.Contains("C680_RUN_L", def.MonitorVariables().Keys);
        Assert.DoesNotContain("C680_GEN_L_FS2020", def.MonitorVariables().Keys);
    }

    [Theory]
    [InlineData("C680_GEN_L_FS2020", true)]
    [InlineData("C680_GEN_R_FS2020", true)]
    [InlineData("C680_APU_GEN_FS2020", true)]
    [InlineData("C680_RUN_L_FS2020", false)]   // the run input follows the ignition set: no re-read needed
    [InlineData("C680_GEN_L", false)]
    public void OnlyTheLineControlsAreReadAgainAfterAPick(string key, bool reread)
        => Assert.Equal(reread, C680ElectricalSources.ShowsLineNotSwitch(key));

    [Fact]
    public void Msfs2020ShowsWhatStbyPwrSwitches()
    {
        Assert.Contains("C680_STBY_BATT_FS2020", C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020));
        Assert.DoesNotContain("C680_STBY_BATT_FS2020", C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024));
        Assert.Equal("ELECTRICAL MASTER BATTERY:3", Vars["C680_STBY_BATT_FS2020"].Name);
        Assert.Equal(SimVarType.SimVar, Vars["C680_STBY_BATT_FS2020"].Type);
    }

    // ---- Controls the MSFS 2020 package (1.0.7) does not have: hidden there (sweep2020, 2026-12-06)

    [Theory]
    [InlineData("C680_PRESS_DUMP_COVER")]   // the cover's state is an input event and an O: var, out of reach on 2020
    [InlineData("C680_CABIN_INTERNET")]     // the 2020 cockpit button toggles a circuit name 2020 does not have
    public void Msfs2020HidesTheControlsItsPackageLacks(string key)
    {
        Assert.True(C680ElectricalSources.IsShownIn(key, C680Sim.Fs2024));
        Assert.False(C680ElectricalSources.IsShownIn(key, C680Sim.Fs2020));
        Assert.True(C680ElectricalSources.LacksFs2020Control(key));
        Assert.Empty(C680Commands.For(key, 1, C680Sim.Fs2020));
        Assert.NotEmpty(C680Commands.For(key, 1, C680Sim.Fs2024));
    }

    [Theory]
    [InlineData("C680_PRESS_DUMP")]
    [InlineData("C680_ELT")]
    [InlineData("C680_HYD_AUX")]
    public void Msfs2020KeepsTheControlsItHas(string key)
    {
        Assert.True(C680ElectricalSources.IsShownIn(key, C680Sim.Fs2020));
        Assert.False(C680ElectricalSources.LacksFs2020Control(key));
    }

    [Fact]
    public void EveryBreakerIsMsfs2024Only()
    {
        Assert.NotEmpty(C680BreakerTable.Rows);
        foreach (var row in C680BreakerTable.Rows)
        {
            Assert.True(C680ElectricalSources.IsShownIn(row.Key, C680Sim.Fs2024), row.Key);
            Assert.False(C680ElectricalSources.IsShownIn(row.Key, C680Sim.Fs2020), row.Key);
            Assert.Empty(C680Commands.For(row.Key, 1, C680Sim.Fs2020));
        }
    }

    [Theory]
    [InlineData("FS2024", true)]
    [InlineData("Unknown", true)]
    [InlineData("FS2020", false)]
    public void TheBreakersSectionIsLeftOutOnMsfs2020(string sim, bool listed)
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        var sections = def.GetPanelStructure();
        Assert.Equal(listed, sections.ContainsKey("Circuit Breakers"));
        Assert.Equal("Cabin and Options", sections.Keys.Last());
        // The panels' control lists keep every breaker bus whatever the simulator: IsShownIn decides what shows.
        Assert.All(C680BreakerBuses.Panels(), p => Assert.Contains(p.Title, def.GetPanelControls().Keys));
    }

    [Fact]
    public void CtrlMOnMsfs2020ListsNoBreakerNorAMissingControl()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2020");
        var rows = def.MonitorVariables().Keys.ToHashSet();
        foreach (var row in C680ElectricalSources.Fs2024OnlyControls)
            Assert.DoesNotContain(row.Fs2024!, rows);
        Assert.False(def.IsPanelControlVisible("C680_PRESS_DUMP_COVER", null));
        Assert.True(def.IsPanelControlVisible("C680_PRESS_DUMP", null));
        def.AttachSimVersion(() => "FS2024");
        Assert.Contains("C680_PRESS_DUMP_COVER", def.MonitorVariables().Keys);
        Assert.Contains(C680BreakerTable.Rows[0].Key, def.MonitorVariables().Keys);
    }

    // The First Officer's "BATT VOLTAGE 24 V minimum" check reads the row through SimKey: on 2020 the EIS's figure.
    [Theory]
    [InlineData("FS2020", "C680_BATT_L_V_FS2020")]
    [InlineData("FS2024", "C680_BATT_L_V")]
    public void TheBatteryVoltsReadersFollowTheSim(string sim, string expected)
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        Assert.Equal(expected, def.SimKey("C680_BATT_L_V"));
    }

    [Fact]
    public void TheRowsFollowTheSimLive()
    {
        string? sim = "Unknown";
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024), def.GetPanelDisplayVariables()["Electrical"]);
        sim = "FS2020";
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020), def.GetPanelDisplayVariables()["Electrical"]);
    }
}
