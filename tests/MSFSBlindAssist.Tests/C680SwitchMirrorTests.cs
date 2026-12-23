using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The app cannot read B: input-event values through a data definition, so the switch positions
/// that live only there are copied once a second into L:vars the definition registers.
/// </summary>
public class C680SwitchMirrorTests
{
    [Fact]
    public void MirrorCopiesEverySwitchTheAppCannotRead()
        => Assert.Equal(
            "(B:ELECTRICAL_Alternator_1) (>L:MSFSBA_C680_GEN_L_POS) " +
            "(B:ELECTRICAL_Alternator_2) (>L:MSFSBA_C680_GEN_R_POS) " +
            "(B:ELECTRICAL_APU_Generator_1) (>L:MSFSBA_C680_APU_GEN_POS) " +
            "(A:MASTER WARNING ACTIVE, Bool) (A:MASTER WARNING ACKNOWLEDGED, Bool) ! and (>L:MSFSBA_C680_MASTER_WARN) " +
            "(A:MASTER CAUTION ACTIVE, Bool) (A:MASTER CAUTION ACKNOWLEDGED, Bool) ! and (>L:MSFSBA_C680_MASTER_CAUT) " +
            "(L:Skyward_Ailerons_Disconnected, Bool) (L:Skyward_Spoiler_Disconnected, Bool) or (>L:MSFSBA_C680_ROLL_DISC) " +
            "(L:Skyward_Elevator_L_Disconnected, Bool) (L:Skyward_Elevator_R_Disconnected, Bool) or (>L:MSFSBA_C680_PITCH_DISC)",
            C680SwitchMirror.Code);

    // One command over MobiFlight's buffer ran none of its copies (2026-12-14 to 12-16: AUX HYD PUMP read Off while on).
    // The longest sequence number a session can reach is counted in.
    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void EachCopyCommandFitsMobiFlightsBuffer(C680Sim sim)
    {
        foreach (string part in C680SwitchMirror.PartsFor(sim))
        {
            string sent = "MF.SimVars.Set." + SimConnectManager.BuildUniqueCalcCode(part, long.MaxValue);
            Assert.True(sent.Length <= MobiFlightWasmModule.MaxCommandChars, $"{sent.Length} characters: {part}");
        }
        Assert.Equal(C680SwitchMirror.CodeFor(sim), string.Join(" ", C680SwitchMirror.PartsFor(sim)));
    }

    // SOV_Logic.xml's CSF logic lets go of the other seat's half: from the left seat Roll sets only
    // Skyward_Spoiler_Disconnected and Pitch only Skyward_Elevator_R_Disconnected, so each row reads its axis on both sides.
    [Theory]
    [InlineData("C680_AIL_DISC", C680SwitchMirror.RollDisconnect, "Roll Controls")]
    [InlineData("C680_ELEV_DISC", C680SwitchMirror.PitchDisconnect, "Pitch Controls")]
    public void EachDisconnectRowReadsItsAxisOnEitherSide(string key, string lvar, string name)
    {
        var row = new SkywardC680Definition().GetVariables()[key];
        Assert.Equal(lvar, row.Name);
        Assert.Equal(name, row.DisplayName);
        Assert.Equal("Connected", row.ValueDescriptions[0]);
        Assert.Equal("Disconnected", row.ValueDescriptions[1]);
    }

    [Fact]
    public void TheDisconnectHandleSaysTheModelsDetents()
        => Assert.Equal(new[] { "Norm", "Roll", "Pitch and Roll", "Pitch" },
            new SkywardC680Definition().GetVariables()["C680_CSF_DISC"].ValueDescriptions.OrderBy(p => p.Key).Select(p => p.Value));

    // The 2020 package has no circuit named ATG_4000_BROADBAND_UT580, and the DUMP cover's state is out of reach there
    // (sweep2020-circuits.md row 3, sweep2020-dump-elt.md section 2): both rows are hidden on 2020, and so are their copies.
    private const string Fs2024OnlyCopies =
        "(A:CIRCUIT SWITCH ON:'ATG_4000_BROADBAND_UT580'_n, Bool) (>L:MSFSBA_C680_CABIN_INTERNET) " +
        "(B:PRESSURIZATION_Dump_Cover) (>L:MSFSBA_C680_DUMP_COVER)";

    [Fact]
    public void CabinInternetAndTheDumpCoverAreCopiedOnMsfs2024Only()
    {
        Assert.Equal(Fs2024OnlyCopies, C680SwitchMirror.Fs2024Only);
        Assert.EndsWith(" " + Fs2024OnlyCopies, C680SwitchMirror.CodeFor(C680Sim.Fs2024));
        Assert.DoesNotContain("CABIN_INTERNET", C680SwitchMirror.CodeFor(C680Sim.Fs2020));
        Assert.DoesNotContain("Dump_Cover", C680SwitchMirror.CodeFor(C680Sim.Fs2020));
    }

    // garminsdk.js ActiveNavSource 0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2: both GPS sources read the one GPS OBS (the
    // three-value case read Gps2 as 0, live check 2026-12-06, 9b). The 2020 WT G3000 1.2.3 has one source for both
    // PFDs, ActiveNavSource:1: :2 read 0 (Nav1) while PFD 2 showed FMS, so the right course read NAV OBS:1 (live
    // check 2026-12-06, check 5). 2024 does the same (live 2026-12-23: a press of PFD 2's Nav Source moved :1, :2 stayed 0).
    [Theory]
    [InlineData(C680Sim.Fs2020, 1, 1)]
    [InlineData(C680Sim.Fs2024, 1, 1)]
    public void EachPfdCourseReadsTheSimulatorsNavSource(C680Sim sim, int left, int right)
        => Assert.Contains(
            "(A:GPS OBS VALUE, degree) (A:GPS OBS VALUE, degree) (A:NAV OBS:2, degree) (A:NAV OBS:1, degree) 4 " +
            $"(L:WTGarmin_Nav_ActiveNavSource:{left}) case (>L:MSFSBA_C680_CRS_1) " +
            "(A:GPS OBS VALUE, degree) (A:GPS OBS VALUE, degree) (A:NAV OBS:2, degree) (A:NAV OBS:1, degree) 4 " +
            $"(L:WTGarmin_Nav_ActiveNavSource:{right}) case (>L:MSFSBA_C680_CRS_2) ",
            C680SwitchMirror.CodeFor(sim));

    // The EXT PWR legends as the 2024 model lights them: ON from SW_SOV_EXT_GEN_TO_RH_EMER_BUS_CONN (2020: SW_SOV_EXT_GEN_CONN,
    // which stays 0 on 2024 with external power on line), AVAIL only while not connected (the raw flag stayed 1; live 2026-12-23).
    [Theory]
    [InlineData(C680Sim.Fs2020, "SW_SOV_EXT_GEN_CONN")]
    [InlineData(C680Sim.Fs2024, "SW_SOV_EXT_GEN_TO_RH_EMER_BUS_CONN")]
    public void TheExtPwrLegendsAreCopiedFromTheSimulatorsConnectedFlag(C680Sim sim, string connected)
    {
        Assert.Contains(
            $"(L:{connected}, Bool) (>L:MSFSBA_C680_EXT_CONN) (L:SW_SOV_EXT_GEN_AVAIL, Bool) (L:{connected}, Bool) ! and (>L:MSFSBA_C680_EXT_AVAIL)",
            C680SwitchMirror.CodeFor(sim));
        var vars = new SkywardC680Definition().GetVariables();
        Assert.Equal(C680SwitchMirror.ExtConnected, vars["C680_EXT_PWR_LIGHT"].Name);
        Assert.Equal(C680SwitchMirror.ExtAvail, vars["C680_EXT_PWR_AVAIL"].Name);
    }

    // MSFS 2024's G3000 v2 never writes L:WT_LNavData_Waypoint_Distance (its LNav figures are bus topics), so the First
    // Officer's "is there a plan to follow" read 0 with a plan loaded; its stock GPS frame read 7008 m (2026-12-23).
    // MSFS 2020 is the other way round, so the row is the larger of the two in both.
    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void TheActiveLegDistanceIsTheLargerOfTheAvionicsAndTheStockFigure(C680Sim sim)
    {
        Assert.Contains("(L:WT_LNavData_Waypoint_Distance, number) (A:GPS WP DISTANCE, meters) max (>L:MSFSBA_C680_LEG_DIST)", C680SwitchMirror.CodeFor(sim));
        Assert.Equal(C680SwitchMirror.LegDistance, new SkywardC680Definition().GetVariables()[SkywardC680Definition.FmsLegDistanceKey].Name);
    }

    // A control or a speaking row streams; a read-only status row (the anti-skid circuit) is read when its panel shows.
    [Fact]
    public void EveryMirrorLVarIsAContinuousVariable()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var lvar in C680SwitchMirror.Targets)
        {
            var def = Assert.Single(vars.Values, d => d.Name == lvar);
            Assert.Equal(SimVarType.LVar, def.Type);
            Assert.True(def.UpdateFrequency == UpdateFrequency.Continuous
                        || (def.RenderAsReadOnlyStatus && def.UpdateFrequency == UpdateFrequency.OnRequest), lvar);
        }
    }

    // The anti-skid is circuit 40 (Anti_skid, bus 12 L_EMER) in the 2020 systems.cfg, where 126 is the weather radar's
    // Weather_off. In the 2024 systems.cfg (read 2026-12-23) it is circuit 275, ANTI_SKID_CONTROLLER_UT002
    // (PR 233 recorded 126, which that file names ENG_AI_TEMP_SENSOR_TD001).
    [Theory]
    [InlineData(C680Sim.Fs2020, 40)]
    [InlineData(C680Sim.Fs2024, 275)]
    public void TheAntiSkidRowReadsTheRunningSimulatorsCircuit(C680Sim sim, int circuit)
    {
        Assert.Equal(circuit, C680ElectricalSources.AntiSkidCircuit(sim));
        Assert.Contains($" (A:CIRCUIT ON:{circuit}, Bool) (>L:MSFSBA_C680_ANTISKID)", C680SwitchMirror.CodeFor(sim));
        var row = new SkywardC680Definition().GetVariables()["C680_ANTISKID"];
        Assert.Equal(C680SwitchMirror.AntiSkid, row.Name);
        Assert.Equal(SimVarType.LVar, row.Type);
        Assert.True(C680ElectricalSources.IsShownIn("C680_ANTISKID", sim));
    }

    [Theory]
    [InlineData(C680SwitchMirror.Course1)]
    [InlineData(C680SwitchMirror.Course2)]
    public void CoursesSpeakOnlyOnceSettled(string lvar)
    {
        // Was cached silent because the mirror updates every second; the settle ([C680-45]) says only where it comes to rest.
        var def = Assert.Single(new SkywardC680Definition().GetVariables(), p => p.Value.Name == lvar);
        Assert.DoesNotContain(def.Key, SkywardC680Definition.SilentCachedReadoutKeys);
        Assert.Contains(def.Key, SkywardC680Definition.SettledReadoutKeys);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public void MirrorRunsOncePerCycleOnTheFirstBatch(int batch, bool runs)
        => Assert.Equal(runs, C680SwitchMirror.RunsOn(batch));

    // The AUX HYD PUMP is circuit 120 in MSFS 2024 and 81 in MSFS 2020, where 120 is DATA_COM (2020 systems.cfg).
    [Theory]
    [InlineData(C680Sim.Fs2024, 120)]
    [InlineData(C680Sim.Fs2020, 81)]
    public void TheAuxHydPumpReadsTheRunningSimulatorsCircuit(C680Sim sim, int circuit)
    {
        Assert.Equal(circuit, C680ElectricalSources.AuxHydPumpCircuit(sim));
        Assert.StartsWith($"{C680SwitchMirror.Code} ", C680SwitchMirror.CodeFor(sim));
        Assert.Contains(" (A:CIRCUIT SWITCH ON:" + circuit + ", Bool) (>L:MSFSBA_C680_HYD_AUX)", C680SwitchMirror.CodeFor(sim));
    }

    // The pick is gated on the circuit's SWITCH: CIRCUIT ON is also 0 with the switch on and the bus dead,
    // and gating on it made a pick of On toggle the switch off.
    [Theory]
    [InlineData(C680Sim.Fs2024, 1, "(A:CIRCUIT SWITCH ON:120, Bool) 0 == if{ 120 (>K:ELECTRICAL_CIRCUIT_TOGGLE) }")]
    [InlineData(C680Sim.Fs2024, 0, "(A:CIRCUIT SWITCH ON:120, Bool) 1 == if{ 120 (>K:ELECTRICAL_CIRCUIT_TOGGLE) }")]
    [InlineData(C680Sim.Fs2020, 1, "(A:CIRCUIT SWITCH ON:81, Bool) 0 == if{ 81 (>K:ELECTRICAL_CIRCUIT_TOGGLE) }")]
    public void TheAuxHydPumpPickTogglesOnlyWhenTheSwitchDiffers(C680Sim sim, double value, string code)
        => Assert.Equal(new[] { new C680Command(code) }, C680Commands.For("C680_HYD_AUX", value, sim));

    [Fact]
    public void TheAuxHydPumpButtonReadsTheMirror()
        => Assert.Equal(C680SwitchMirror.AuxHydPump, new SkywardC680Definition().GetVariables()["C680_HYD_AUX"].Name);
}
