namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Copies the C680 switch positions the app cannot read into L:vars it can. The generator and
/// APU generator switches live only in B: input events (0 ON / 1 OFF / 2 RESET), and the Cabin
/// Internet button is a named circuit (the DUMP cover is an input event too); a SimConnect data definition reads neither, the calculator
/// does. The definition runs <see cref="CodeFor"/> once per continuous-batch cycle.
/// </summary>
public static class C680SwitchMirror
{
    public const string GenLeft = "MSFSBA_C680_GEN_L_POS";
    public const string GenRight = "MSFSBA_C680_GEN_R_POS";
    public const string ApuGen = "MSFSBA_C680_APU_GEN_POS";
    public const string CabinInternet = "MSFSBA_C680_CABIN_INTERNET";
    public const string DumpCover = "MSFSBA_C680_DUMP_COVER";
    public const string MasterWarn = "MSFSBA_C680_MASTER_WARN";
    public const string MasterCaut = "MSFSBA_C680_MASTER_CAUT";
    public const string Course1 = "MSFSBA_C680_CRS_1";
    public const string Course2 = "MSFSBA_C680_CRS_2";
    /// <summary>Each PFD's active nav source (0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2), for the output Alt+P readout's needles.</summary>
    public const string NavSource1 = "MSFSBA_C680_NAV_SOURCE_1";
    public const string NavSource2 = "MSFSBA_C680_NAV_SOURCE_2";

    /// <summary>
    /// The Control Disconnect Handle's result per axis, either side: SOV_Logic.xml's CSF logic (lines 1512-1561) lets go
    /// of the OTHER seat's half, so which flag a pull sets depends on who flies (L:SW_SOV_Pilot_CoPilot_Control). Roll is
    /// <c>Skyward_Ailerons_Disconnected</c> (copilot flying) or <c>Skyward_Spoiler_Disconnected</c> (pilot flying); pitch is
    /// <c>Skyward_Elevator_R_Disconnected</c> (pilot flying) or <c>_L_</c> (copilot flying). Each flag alone read
    /// "Connected" after a pull from the other seat.
    /// </summary>
    public const string RollDisconnect = "MSFSBA_C680_ROLL_DISC";
    public const string PitchDisconnect = "MSFSBA_C680_PITCH_DISC";

    public const string AuxHydPump = "MSFSBA_C680_HYD_AUX";
    public const string AntiSkid = "MSFSBA_C680_ANTISKID";
    /// <summary>The EXT PWR button's two legends, as the model lights them: its ON legend (the simulator's own
    /// connected flag, <see cref="C680ElectricalSources.ExtPowerConnectedLVar"/>) and AVAIL, lit only while not connected.</summary>
    public const string ExtConnected = "MSFSBA_C680_EXT_CONN";
    public const string ExtAvail = "MSFSBA_C680_EXT_AVAIL";
    /// <summary>
    /// The distance to the active leg's end, metres, above 0 while the FMS has an active leg: the larger of the WT
    /// G3000's own <c>L:WT_LNavData_Waypoint_Distance</c> and the stock <c>GPS WP DISTANCE</c>. MSFS 2020's G3000 writes
    /// the L:var and its stock frame reads 0 on the ground; MSFS 2024's G3000 v2 keeps the LNav figures on its event bus
    /// and never writes the L:var, while its stock frame read 7008 m at the stand with a plan loaded (2026-12-23).
    /// </summary>
    public const string LegDistance = "MSFSBA_C680_LEG_DIST";

    public static IReadOnlyList<string> Targets { get; } = new[] { GenLeft, GenRight, ApuGen, CabinInternet, DumpCover, MasterWarn, MasterCaut, RollDisconnect, PitchDisconnect, Course1, Course2, NavSource1, NavSource2, AuxHydPump, AntiSkid, ExtConnected, ExtAvail, LegDistance };

    /// <summary>
    /// The string run each cycle in <paramref name="sim"/>: <see cref="Code"/>, the two PFD courses and nav sources (whose
    /// source L:var differs by simulator, <see cref="NavSourceIndex"/>; a data definition cannot read an indexed L:var
    /// there, the calculator can, as the courses show), then the AUX HYD PUMP's circuit switch and the
    /// anti-skid's circuit, each a different circuit in each simulator (<see cref="C680ElectricalSources.AuxHydPumpCircuit"/>,
    /// <see cref="C680ElectricalSources.AntiSkidCircuit"/>), then on MSFS 2024 only <see cref="Fs2024Only"/>. The AUX
    /// button row shows the switch the pilot sets; whether the pump runs is the "Aux Pump" row. The anti-skid row says
    /// whether its circuit is powered.
    /// </summary>
    public static string CodeFor(C680Sim sim) => string.Join(" ", PartsFor(sim));

    /// <summary>
    /// <see cref="CodeFor"/> as the separate calculator commands the definition sends, each short enough for MobiFlight's
    /// command (<see cref="SimConnect.MobiFlightWasmModule.MaxCommandChars"/>): one string over it ran none of its
    /// copies (2026-12-14 to 12-16: 1161 characters on 2020, every copied row frozen, AUX HYD PUMP read Off while on).
    /// </summary>
    public static IReadOnlyList<string> PartsFor(C680Sim sim) => new[]
    {
        Code,
        $"{CourseOf(sim, 1)} (>L:{Course1}) {CourseOf(sim, 2)} (>L:{Course2}) " +
        $"{NavSourceOf(sim, 1)} (>L:{NavSource1}) {NavSourceOf(sim, 2)} (>L:{NavSource2})",
        ExtPowerOf(sim),
        $"(A:CIRCUIT SWITCH ON:{C680ElectricalSources.AuxHydPumpCircuit(sim)}, Bool) (>L:{AuxHydPump}) " +
        $"(A:CIRCUIT ON:{C680ElectricalSources.AntiSkidCircuit(sim)}, Bool) (>L:{AntiSkid})" +
        (sim == C680Sim.Fs2024 ? " " + Fs2024Only : ""),
    };

    /// <summary>
    /// The EXT PWR legends. Connected is the simulator's own flag; AVAIL is the plugin's
    /// <c>L:SW_SOV_EXT_GEN_AVAIL</c> while not connected, as the 2024 model lights it (SOV_Logic.xml,
    /// ELECTRICAL_Switch_ExternalPower_1_SEQ2_new): the raw flag stayed 1 with external power on line (live 2026-12-23).
    /// </summary>
    private static string ExtPowerOf(C680Sim sim)
    {
        string connected = $"(L:{C680ElectricalSources.ExtPowerConnectedLVar(sim)}, Bool)";
        return $"{connected} (>L:{ExtConnected}) (L:SW_SOV_EXT_GEN_AVAIL, Bool) {connected} ! and (>L:{ExtAvail}) " +
               $"(L:WT_LNavData_Waypoint_Distance, number) (A:GPS WP DISTANCE, meters) max (>L:{LegDistance})";
    }

    public static string Code { get; } =
        $"(B:ELECTRICAL_Alternator_1) (>L:{GenLeft}) " +
        $"(B:ELECTRICAL_Alternator_2) (>L:{GenRight}) " +
        $"(B:ELECTRICAL_APU_Generator_1) (>L:{ApuGen}) " +
        // The master lamps light while a warning/caution is active AND not yet acknowledged (the glareshield template).
        $"(A:MASTER WARNING ACTIVE, Bool) (A:MASTER WARNING ACKNOWLEDGED, Bool) ! and (>L:{MasterWarn}) " +
        $"(A:MASTER CAUTION ACTIVE, Bool) (A:MASTER CAUTION ACKNOWLEDGED, Bool) ! and (>L:{MasterCaut}) " +
        $"(L:Skyward_Ailerons_Disconnected, Bool) (L:Skyward_Spoiler_Disconnected, Bool) or (>L:{RollDisconnect}) " +
        $"(L:Skyward_Elevator_L_Disconnected, Bool) (L:Skyward_Elevator_R_Disconnected, Bool) or (>L:{PitchDisconnect})";

    /// <summary>
    /// The copies only MSFS 2024 runs: the Cabin Internet button's named circuit and the DUMP cover's input event. The
    /// 2020 package has neither (its systems.cfg has no circuit by that name, and the cover's state is out of reach
    /// there), so both rows are left out on 2020 (<see cref="C680ElectricalSources.Fs2024OnlyControls"/>).
    /// </summary>
    public static string Fs2024Only { get; } =
        $"(A:CIRCUIT SWITCH ON:'{C680Commands.CabinInternetCircuit}'_n, Bool) (>L:{CabinInternet}) " +
        $"(B:PRESSURIZATION_Dump_Cover) (>L:{DumpCover})";

    /// <summary>
    /// The course one PFD's knob sets: the knob template's own GET_COURSE over that PFD's active nav source,
    /// <c>L:WTGarmin_Nav_ActiveNavSource:n</c> (garminsdk.js ActiveNavSource: 0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2). The
    /// G3000's PfdCourseKnobInputHandler sends <c>K:GPS_OBS_*</c> for either GPS, so both FMS sources read the one GPS
    /// OBS VALUE. The template's three-value case had no Gps2 (live check 2026-12-06, 9b).
    /// </summary>
    private static string CourseOf(C680Sim sim, int pfd)
        => $"(A:GPS OBS VALUE, degree) (A:GPS OBS VALUE, degree) (A:NAV OBS:2, degree) (A:NAV OBS:1, degree) 4 (L:WTGarmin_Nav_ActiveNavSource:{NavSourceIndex(sim, pfd)}) case";

    /// <summary>The active nav source PFD <paramref name="pfd"/> shows its needles for.</summary>
    private static string NavSourceOf(C680Sim sim, int pfd) => $"(L:WTGarmin_Nav_ActiveNavSource:{NavSourceIndex(sim, pfd)})";

    /// <summary>
    /// Which <c>ActiveNavSource:n</c> PFD <paramref name="pfd"/> follows: 1, in both simulators. The MSFS 2020 WT G3000
    /// (1.2.3) keeps one source for both PFDs: every PFD and GTC builds its active-source indicator on index 1
    /// (wtg3000common.js <c>new G3000ActiveSourceNavIndicator(this.navSources, this.bus, 1)</c>), and the MFD's
    /// ActiveNavSourceManager writes only <c>:1</c> ("TODO: Support both active nav sources"), so <c>:2</c> stays 0
    /// (Nav1) while PFD 2 shows FMS (live check 2026-12-06, check 5). MSFS 2024 does the same (live 2026-12-23: PFD 2
    /// showed FMS with <c>:2</c> at 0, and a press of its Nav Source moved <c>:1</c> from 2 to 0, <c>:2</c> stayed).
    /// </summary>
    public static int NavSourceIndex(C680Sim sim, int pfd) => 1;

    /// <summary>Once a second: batch numbers are 1-based and every cycle starts at 1.</summary>
    public static bool RunsOn(int batchNum) => batchNum == 1;
}
