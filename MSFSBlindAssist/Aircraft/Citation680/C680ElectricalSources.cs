namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>The simulator the Sovereign+ is flying in: its electrical rows read different sources in each.</summary>
public enum C680Sim { Fs2024, Fs2020 }

/// <summary>
/// One status row of the Electrical or APU panel: the variable key that feeds it in each simulator,
/// or null where the simulator has no source for it (the row is then left out there).
/// </summary>
public readonly record struct C680ElecRow(string? Fs2024, string? Fs2020);

/// <summary>
/// THE per-simulator mapping of the Sovereign+ electrical rows: which variable key each row reads in
/// MSFS 2024 and in MSFS 2020. The names behind the keys are built beside the panel's other variables
/// (SkywardC680Definition.LeftTilt.cs); this only says which key shows where.
///
/// MSFS 2024 rows are exactly upstream PR #233's, as measured there: the plugin's own bus lines
/// (<c>LINE CONNECTION ON:n</c>) and <c>ELECTRICAL GENERATOR VOLTAGE/AMPS:n</c>.
///
/// MSFS 2020 knows neither (NAME_UNRECOGNIZED, measured 2026-12-03 on package 1.0.7), and the 2020
/// package wires the generators straight to buses with no lines. There the rows read what the vendor's
/// own MFD code reads on 2020 (SovereignMfdPlugins.js, its <c>is2024</c> branches):
/// <c>ELECTRICAL GENALT BUS VOLTAGE/AMPS:n</c> (alternator 1 left, 2 right, 3 APU) and the bus-connection
/// mirrors SOV_Logic.xml publishes (<c>L:SW_SOV_L_ELEC_BUS_TO_GEN</c> …), plus the battery volts and amps the
/// MFD shows and the main buses' own voltages, which 2020's stock bus model carries. The battery volts are the
/// EIS's BATT V (<c>L:SW_SOV_ELECTRICAL_BATT_L/R_VOLTS</c>, the battery's bus while connected): the stock
/// <c>ELECTRICAL BATTERY VOLTAGE:n</c> read 20.4 / 21.4 V against the EIS's 28 with the APU generator on line
/// (measured 2026-12-14).
///
/// Every key in both columns is registered whatever the simulator; each 2020-only key is an on-request
/// readout on its own data definition, never in the shared batch, so a name the other sim refuses
/// shifts nothing ([VAR-7], [C680-38]). The panel shows only the running simulator's column ([C680-37]); Unknown
/// (not yet connected) reads as 2024, the PR's rows. The same holds for the few panel controls whose
/// state differs by simulator (<see cref="Switches"/>): RUN/STOP, GEN L/R and APU GEN, and for the controls the
/// 2020 package does not have at all (<see cref="Fs2024OnlyControls"/>).
/// </summary>
public static class C680ElectricalSources
{
    /// <summary>Suffix of the keys that exist for MSFS 2020 only.</summary>
    public const string Fs2020Suffix = "_FS2020";

    /// <summary>The key a 2024 row's 2020 counterpart is registered under.</summary>
    public static string Fs2020Key(string fs2024Key) => fs2024Key + Fs2020Suffix;

    /// <summary>"FS2020" (SimConnectManager.DetectedSimulatorVersion) is 2020; anything else, Unknown included, the PR's 2024 rows.</summary>
    public static C680Sim SimFrom(string? detectedSimulatorVersion)
        => detectedSimulatorVersion == "FS2020" ? C680Sim.Fs2020 : C680Sim.Fs2024;

    /// <summary>
    /// The AUX HYD PUMP's electrical circuit, which the button reads and toggles: 120 in MSFS 2024 (the PR's
    /// AUX_HYD_PUMP_MT001), 81 in MSFS 2020, whose systems.cfg (package 1.0.7, line 190) names circuit 81
    /// AUX_HYD_PUMP and circuit 120 DATA_COM.
    /// </summary>
    public static int AuxHydPumpCircuit(C680Sim sim) => sim == C680Sim.Fs2020 ? 81 : 120;

    /// <summary>
    /// The anti-skid's electrical circuit, the Landing Gear panel's "Anti-Skid Circuit" row: 40 in MSFS 2020, whose
    /// systems.cfg (package 1.0.7, line 143) names circuit 40 Anti_skid on bus 12 L_EMER (its circuit 126 is
    /// Weather_off, the weather radar's). 275 in MSFS 2024, whose systems.cfg (package 1.0.7, read 2026-12-23) names
    /// circuit 275 ANTI_SKID_CONTROLLER_UT002 and circuit 126, which PR 233 recorded with no source,
    /// ENG_AI_TEMP_SENSOR_TD001; see docs/citation680.md, "MSFS 2020 package gaps".
    /// </summary>
    public static int AntiSkidCircuit(C680Sim sim) => sim == C680Sim.Fs2020 ? 40 : 275;

    /// <summary>
    /// The L:var the EXT PWR button's ON legend reads: <c>SW_SOV_EXT_GEN_TO_RH_EMER_BUS_CONN</c> in MSFS 2024
    /// (SOV_Logic.xml, ELECTRICAL_Switch_ExternalPower_1 SEQ1, package 1.0.7; it followed <c>LINE CONNECTION ON:637</c>
    /// live, 2026-12-23), <c>SW_SOV_EXT_GEN_CONN</c> in MSFS 2020, which stays 0 on 2024 with external power on line.
    /// </summary>
    public static string ExtPowerConnectedLVar(C680Sim sim)
        => sim == C680Sim.Fs2020 ? "SW_SOV_EXT_GEN_CONN" : "SW_SOV_EXT_GEN_TO_RH_EMER_BUS_CONN";

    private static C680ElecRow Both(string key) => new(key, key);
    private static C680ElecRow Split(string fs2024Key) => new(fs2024Key, Fs2020Key(fs2024Key));
    private static C680ElecRow Only2020(string key) => new(null, key);
    private static C680ElecRow Only2024(string key) => new(key, null);

    /// <summary>The Electrical panel's status rows, in display order.</summary>
    public static IReadOnlyList<C680ElecRow> Electrical { get; } = new[]
    {
        Split("C680_BATT_L_V"), Only2020("C680_BATT_L_A_FS2020"),
        Split("C680_BATT_R_V"), Only2020("C680_BATT_R_A_FS2020"),
        Split("C680_GEN_L_ON"), Split("C680_GEN_L_V"), Split("C680_GEN_L_A"),
        Split("C680_GEN_R_ON"), Split("C680_GEN_R_V"), Split("C680_GEN_R_A"),
        Split("C680_APU_V"), Split("C680_APU_A"),
        Both("C680_EXT_PWR_AVAIL"), Split("C680_EXT_PWR_ON"), Both("C680_EXT_PWR_V"),
        Split("C680_BUS_TIE_CONN"), Both("C680_AVN_POWER"),
        Only2020("C680_BUS_L_ELEC_V_FS2020"), Only2020("C680_BUS_R_ELEC_V_FS2020"),
        Only2020("C680_BUS_L_EMER_V_FS2020"), Only2020("C680_BUS_R_EMER_V_FS2020"),
        Only2020("C680_BUS_L_AVN_V_FS2020"), Only2020("C680_BUS_R_AVN_V_FS2020"),
        Both("C680_STBY_LED_G"), Both("C680_STBY_LED_A"), Only2020("C680_STBY_BATT_FS2020"),
    };

    /// <summary>The APU panel's status rows, in display order.</summary>
    public static IReadOnlyList<C680ElecRow> Apu { get; } = new[]
    {
        Both("C680_APU_RPM"), Split("C680_APU_GEN_ON"), Both("C680_APU_FIRE"),
    };

    /// <summary>The keys <paramref name="rows"/> show in <paramref name="sim"/>, in order.</summary>
    public static List<string> Keys(IEnumerable<C680ElecRow> rows, C680Sim sim)
        => rows.Select(r => sim == C680Sim.Fs2020 ? r.Fs2020 : r.Fs2024).OfType<string>().ToList();

    /// <summary>Every key that exists for MSFS 2020 only (the definition registers each).</summary>
    public static IEnumerable<string> Fs2020OnlyKeys
        => Electrical.Concat(Apu).Where(r => r.Fs2020 != null && r.Fs2020 != r.Fs2024).Select(r => r.Fs2020!);

    /// <summary>
    /// The panel CONTROLS whose state differs by simulator. Both keys of each pair sit in the panel's control
    /// list; the definition shows the running simulator's one (<c>IsPanelControlVisible</c>) and keeps the other
    /// silent. On MSFS 2020 (measured 2026-12-05, package 1.0.7):
    /// RUN/STOP reads the plugin's own run input <c>L:SW_SOV_ENGINE_RUN:n</c> on its own subscription (2024 reads the same input in the batch);
    /// no GEN or APU GEN switch position is readable at all (the plugin keeps it in a JS subject, and
    /// <c>B:</c> reads answer nothing from MobiFlight), so the 2020 control shows the generator's line
    /// connection, in words that say so ("On line" / "Off line"), never a switch position the sim does not have.
    /// </summary>
    public static IReadOnlyList<C680ElecRow> Switches { get; } = new[]
    {
        Split("C680_GEN_L"), Split("C680_GEN_R"), Split("C680_APU_GEN"), Split("C680_RUN_L"), Split("C680_RUN_R"),
    };

    /// <summary>The MSFS 2020 controls that show a generator's line connection, not its switch: a pick may not move it.</summary>
    public static bool ShowsLineNotSwitch(string key)
        => key is "C680_GEN_L_FS2020" or "C680_GEN_R_FS2020" or "C680_APU_GEN_FS2020";

    /// <summary>
    /// The panel controls the MSFS 2020 package (1.0.7) does not have, so they are left out there: what the 2020
    /// cockpit cannot do, BA does not offer. Each is a decision recorded in docs/citation680.md, "MSFS 2020 package
    /// gaps", to be checked again on every Skyward update:
    /// <list type="bullet">
    /// <item>the DUMP cover: its state is the input event and a component-local <c>O:</c> var, neither readable nor
    /// settable from outside on 2020 ([C680-21]), so DUMP itself acts without it there ([C680-28]);</item>
    /// <item>Cabin Internet: the 2020 cockpit button toggles the 2024 circuit name ATG_4000_BROADBAND_UT580, which the
    /// 2020 systems.cfg does not have (SOV_Logic.xml:233-240), so the button does nothing there;</item>
    /// <item>every circuit breaker (<see cref="C680BreakerTable"/>): the 2020 model has no SOV_Circuit_Breakers.xml
    /// (its include is commented out, C680_INT.xml:22 and :33) and its systems.cfg no electrical lines to pull.</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<C680ElecRow> Fs2024OnlyControls { get; } =
        new[] { Only2024("C680_PRESS_DUMP_COVER"), Only2024("C680_CABIN_INTERNET"), Only2024("C680_CABIN_INTERNET" + C680Pushes.Suffix) }
            .Concat(C680BreakerTable.Rows.Select(r => Only2024(r.Key)))
            .ToArray();

    /// <summary>Whether <paramref name="key"/> is a control the MSFS 2020 package lacks (<see cref="Fs2024OnlyControls"/>): it writes nothing there.</summary>
    public static bool LacksFs2020Control(string key) => Fs2024OnlyKeys.Contains(key);

    private static readonly HashSet<string> Fs2024OnlyKeys = new(Fs2024OnlyControls.Select(r => r.Fs2024!), StringComparer.Ordinal);

    // Every key one simulator alone shows, with that simulator: built once, as IsShownIn runs on every update.
    private static readonly Dictionary<string, C680Sim> ShownOnlyIn = BuildShownOnlyIn();

    private static Dictionary<string, C680Sim> BuildShownOnlyIn()
    {
        var only = new Dictionary<string, C680Sim>(StringComparer.Ordinal);
        foreach (var row in Switches.Concat(Electrical).Concat(Apu).Concat(Fs2024OnlyControls))
        {
            if (row.Fs2024 == row.Fs2020) continue;
            if (row.Fs2024 != null) only.TryAdd(row.Fs2024, C680Sim.Fs2024);
            if (row.Fs2020 != null) only.TryAdd(row.Fs2020, C680Sim.Fs2020);
        }
        return only;
    }

    /// <summary>
    /// Whether <paramref name="key"/> belongs on the panel and in Ctrl+M in <paramref name="sim"/>: false only for a
    /// <see cref="Switches"/> key, or a status row's key, that only the other simulator reads (a 2024 generator's
    /// line, which speaks there, has no Ctrl+M row on 2020), and for a control the 2020 package lacks
    /// (<see cref="Fs2024OnlyControls"/>). Its value is then a wrong or meaningless reading there.
    /// </summary>
    public static bool IsShownIn(string key, C680Sim sim)
        => !ShownOnlyIn.TryGetValue(key, out var only) || only == sim;
}
