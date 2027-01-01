using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.MD11;
using MSFSBlindAssist.FirstOfficer.Generic;

namespace MSFSBlindAssist.FirstOfficer.MD11;

/// <summary>
/// The TFDi MD-11 First Officer's state evaluator. Reads the SimConnect cache by the definition's
/// node-id keys (switches and latches OnRequest — polled here each second by the FO window —
/// lamps on the 1 Hz batch, exports continuous). NaN until read, never 0. Lamp-derived fields are
/// NaN while the annunciators are unpowered, because a dark lamp then means nothing.
/// Engine 3's N2 arrives through <see cref="IFoEngine3N2Sink"/>.
/// </summary>
public sealed class Md11FoStateEvaluator : LVarStateEvaluator, IFoEngine3N2Sink, IMd11FoFlightState
{
    public const double EngineRunningN2 = Md11FoSwitching.EngineRunningN2;

    private double _eng3N2 = double.NaN;

    public void SetEngine3N2(double eng3N2) => Volatile.Write(ref _eng3N2, eng3N2);

    public double EngineN2(int engine) => engine switch
    {
        1 => Eng1N2,
        2 => Eng2N2,
        3 => Volatile.Read(ref _eng3N2),
        _ => double.NaN,
    };

    public bool? OnGround
    {
        get
        {
            double v = GetValue("SIM_ON_GROUND");
            return double.IsNaN(v) ? null : v > 0.5;
        }
    }

    /// <summary>The SimBrief takeoff flap as a Dial-A-Flap setting, or null (no plan / out of 10–25°).</summary>
    public int? TakeoffDialAFlap
        => GetTakeoffFlaps() is int f && Md11FoSwitching.IsDialAFlapDegrees(f) ? f : null;

    private static readonly string[] PollFields =
    {
        "MD11_OVHD_ELEC_BATT_BT", "MD11_OVHD_ELEC_EMER_PWR_KB", "MD11_OVHD_ELEC_SYSTEM_SEL_BT",
        "MD11_OVHD_ELEC_SMOKE_ELEC_AIR_KB",
        "MD11_OVHD_FUEL_SYSTEM_SEL_BT", "MD11_OVHD_HYD_SYSTEM_SEL_BT", "MD11_OVHD_PNEU_SYSTEM_SEL_BT",
        "MD11_OVHD_PNEU_CABIN_SYSTEM_SEL_BT", "MD11_OVHD_PNEU_APU_BLEED_BT", ApuStartLatch,
        "MD11_OVHD_IRS_1_KB", "MD11_OVHD_IRS_2_KB", "MD11_OVHD_IRS_3_KB",
        "MD11_OVHD_FUEL_DUMP_BT", "MD11_OVHD_FUEL_DUMP_GRD", "MD11_OVHD_FUEL_MANF_DRAIN_GRD",
        "MD11_OVHD_LTS_LDG_L_SW", "MD11_OVHD_LTS_LDG_R_SW", "MD11_OVHD_LTS_NOSE_SW",
        "MD11_OVHD_LTS_NO_SMOKE_SW", "MD11_OVHD_LTS_SEAT_BELTS_SW", "MD11_OVHD_LTS_EMER_SW",
        "MD11_OVHD_WNDSHLD_AICE_L_BT", "MD11_OVHD_WNDSHLD_AICE_R_BT", "MD11_OVHD_WNDSHLD_AICE_BT",
        "MD11_OVHD_WNDSHLD_AICE_DEFOG_BT",
        "MD11_OVHD_PNEU_FWD_CARGO_TEMP", "MD11_OVHD_PNEU_AFT_CARGO_TEMP",
        "MD11_AOVHD_EVAC_SW", "MD11_AOVHD_EVAC_GRD", "MD11_AOVHD_GPWS_SW", "MD11_AOVHD_GPWS_GRD",
        "MD11_THR_L_START_SW", "MD11_THR_C_START_SW", "MD11_THR_R_START_SW",
        "MD11_THR_L_FUEL_SW", "MD11_THR_C_FUEL_SW", "MD11_THR_R_FUEL_SW",
        "MD11_THR_PARK_LVR", "MD11_MIP_GEAR_SW", "MD11_CTR_AUTOBRAKE_SW",
        "MD11_PED_XPNDR_MODE_KB", "MD11_PED_XPNDR_ALT_RPTG_KB",
        "MD11_OVHD_FLTCTL_FLAPLIM_KB",
        TFDiMD11Definition.FoWxrOffReadKey,
        // The gear legs the read-only gear checks read (Md11GearConfirmation, FO-13).
        TFDiMD11Definition.FoGearLegKeys[0], TFDiMD11Definition.FoGearLegKeys[1], TFDiMD11Definition.FoGearLegKeys[2],
    };

    public override IReadOnlyList<string> OnRequestPollFields => PollFields;

    // ------------------------------------------------------------------ synthetic fields

    private delegate double Fn(Func<string, double> read);
    private sealed record Synth(string[] Inputs, Fn Compute);

    private static double B(bool b) => b ? 1 : 0;
    private static bool Known(params double[] v) => v.All(x => !double.IsNaN(x));
    private static double? N(double v) => double.IsNaN(v) ? null : v;
    private static bool Lit(double v) => v > Md11ControlState.LitThreshold;

    private static readonly string[] PowerInputs = { TFDiMD11Definition.DcPowerKey, TFDiMD11Definition.Dc1BusOffKey };

    private static bool Powered(Func<string, double> r)
        => Md11ControlState.IsPowered(N(r(TFDiMD11Definition.DcPowerKey)), N(r(TFDiMD11Definition.Dc1BusOffKey)));

    /// <summary>A field computed from lamps: NaN unless powered and every lamp read.</summary>
    private static Synth Lamps(Func<double[], bool> ok, params string[] lamps)
        => new(lamps.Concat(PowerInputs).ToArray(), r =>
        {
            if (!Powered(r)) return double.NaN;
            var v = lamps.Select(r).ToArray();
            return Known(v) ? B(ok(v)) : double.NaN;
        });

    /// <summary>A field computed from switch/export values: NaN unless every one was read.</summary>
    private static Synth Vars(Func<double[], bool> ok, params string[] keys)
        => new(keys, r =>
        {
            var v = keys.Select(r).ToArray();
            return Known(v) ? B(ok(v)) : double.NaN;
        });

    private static bool Pos(double v, double p) => Md11FoSwitching.AtPosition(v, p);

    private const string ExtPowerOnLamp = "MD11_OVHD_ELEC_EXT_PWR_ON_LT";
    private const string ApuPowerOnLamp = "MD11_OVHD_ELEC_APU_PWR_ON_LT";
    private static readonly string[] ExtPowerInputs = new[] { ExtPowerOnLamp }.Concat(PowerInputs).ToArray();

    /// <summary>
    /// A power source (external or APU power) by its ON lamp: 1 lit, 0 dark or with nothing
    /// powering the DC busses, NaN while the lamp or the gate is unread. A source that is on powers
    /// the busses, so on the battery alone (DC1 OFF lit) or cold it cannot be on, where every lamp
    /// field reads NaN. A LIT ON lamp is on whatever the gate says (the executor's rule: the gate
    /// can lag its own lamp).
    /// </summary>
    private static double SourceOn(Func<string, double> r, string onLamp)
    {
        double on = r(onLamp);
        if (Known(on) && Lit(on)) return 1;
        if (!Known(r(TFDiMD11Definition.DcPowerKey), r(TFDiMD11Definition.Dc1BusOffKey))) return double.NaN;
        if (!Powered(r)) return 0;
        return Known(on) ? 0 : double.NaN;
    }

    private static double Not(double v) => double.IsNaN(v) ? double.NaN : 1 - v;

    private static double ApuOrExtPowerOn(Func<string, double> r)
    {
        double ext = SourceOn(r, ExtPowerOnLamp), apu = SourceOn(r, ApuPowerOnLamp);
        if (ext > 0.5 || apu > 0.5) return 1;
        return Known(ext, apu) ? 0 : double.NaN;
    }

    private const string ApuPowerAvailLamp = "MD11_OVHD_ELEC_APU_PWR_AVAIL_LT";
    private static readonly string[] EngineN2Fields = { "FO_ENG1_N2", "FO_ENG2_N2", "FO_ENG3_N2" };
    /// <summary>The aft-overhead APU START button's own variable: a latch, 1 from its press to its next (measured 2026-12-16).</summary>
    internal const string ApuStartLatch = TFDiMD11Definition.FoApuStartLatchKey;
    /// <summary>The aft-overhead APU ON lamp: lit over an APU a button commands, dark over one only its bleed keeps running.</summary>
    internal const string ApuCommandedLamp = "MD11_AOVHD_APU_ON_LT";
    private static readonly string[] ApuStandbyInputs =
        new[] { "MD11_APU_STATE", ApuPowerOnLamp, ApuPowerAvailLamp, ApuStartLatch, ApuCommandedLamp }
            .Concat(EngineN2Fields).Concat(PowerInputs).ToArray();

    /// <summary>
    /// The APU standing by under the engine generators WITH its power requested: running with AVAIL
    /// lit and APU PWR ON dark while an engine runs, started from APU PWR. Measured 2026-12-16 at
    /// idle: ON stays dark for as long as an engine generator carries the busses, the APU takes
    /// them by itself at the fuel cut (ON lit within 10 s), and an APU PWR press there shuts the
    /// APU down. An APU started from the aft-overhead APU START button shows the same lamps with
    /// its power NOT requested: at the fuel cut the aircraft went dark and the APU stopped. Only
    /// the START button's latch tells them apart (1 after its start, 0 after an APU PWR start),
    /// and a latched START says nothing of a request made since, so it is never standing by. Nor
    /// is an APU only its bleed keeps running (aft-overhead ON dark). 1 only on an engine read
    /// running, the latch read 0 and that lamp lit; 0 on a definite no; NaN unpowered or while
    /// what decides it is unread.
    /// </summary>
    private static double ApuStandingBy(Func<string, double> r)
    {
        if (!Known(r(TFDiMD11Definition.DcPowerKey), r(TFDiMD11Definition.Dc1BusOffKey)) || !Powered(r)) return double.NaN;
        double state = r("MD11_APU_STATE"), on = r(ApuPowerOnLamp), avail = r(ApuPowerAvailLamp);
        if (!Known(state)) return double.NaN;
        if (!Pos(state, 2)) return 0;
        if (!Known(on, avail)) return double.NaN;
        if (!Lit(avail) || Lit(on)) return 0;
        var n2 = EngineN2Fields.Select(r).ToArray();
        if (!n2.Any(x => x >= Md11FoSwitching.EngineRunningN2)) return Known(n2) ? 0 : double.NaN;
        double latch = r(ApuStartLatch), commanded = r(ApuCommandedLamp);
        if (Known(latch) && latch > 0.5 || Known(commanded) && !Lit(commanded)) return 0;
        return Known(latch, commanded) ? 1 : double.NaN;
    }

    private static readonly Dictionary<string, Synth> Synthetics = new(StringComparer.Ordinal)
    {
        ["FO_POWERED"] = new(PowerInputs, r => B(Powered(r))),

        // ---- lamps (need power) ----
        ["FO_NAV_ON"] = Lamps(v => !Lit(v[0]), "MD11_OVHD_LTS_NAV_LT"),                   // OFF legend dark
        ["FO_BEACON_ON"] = Lamps(v => !Lit(v[0]), "MD11_OVHD_LTS_BCN_LT"),
        ["FO_STROBES_ON"] = Lamps(v => !Lit(v[0]), "MD11_OVHD_LTS_HI_INT_LT"),
        ["FO_LOGO_ON"] = Lamps(v => Lit(v[0]), "MD11_OVHD_LTS_LOGO_ON_LT"),
        ["FO_RWY_TURNOFF_OFF"] = Lamps(v => !Lit(v[0]) && !Lit(v[1]),
            "MD11_OVHD_LTS_RWY_TURNOFF_L_LT", "MD11_OVHD_LTS_RWY_TURNOFF_R_LT"),
        ["FO_DOME_OFF"] = Lamps(v => !Lit(v[0]), "MD11_LTS_DOME"),
        // ON and OFF are one fact (SourceOn). ON is a definite 0 on the battery alone or cold, never
        // NaN: a Power Up tick of "External power: ON" with no GPU now reverts with "Unable to
        // complete" instead of staying ticked over nothing (the checklist skips NaN).
        ["FO_EXT_POWER_ON"] = new(ExtPowerInputs, r => SourceOn(r, ExtPowerOnLamp)),
        // The Shutdown line must tick on the battery alone, where every lamp field reads NaN.
        ["FO_EXT_POWER_OFF"] = new(ExtPowerInputs, r => Not(SourceOn(r, ExtPowerOnLamp))),
        ["FO_APU_POWER_ON"] = Lamps(v => Lit(v[0]), ApuPowerOnLamp),
        // APU power or external power carries the busses.
        ["FO_APU_OR_EXT_POWER_ON"] = new(new[] { ExtPowerOnLamp, ApuPowerOnLamp }.Concat(PowerInputs).ToArray(), ApuOrExtPowerOn),
        ["FO_APU_STANDING_BY"] = new(ApuStandbyInputs, ApuStandingBy),
        // Parking's guard before the fuel cut: a source carries the busses, or the APU will.
        ["FO_POWER_SOURCE_READY"] = new(new[] { ExtPowerOnLamp }.Concat(ApuStandbyInputs).ToArray(), r =>
        {
            double on = ApuOrExtPowerOn(r), standby = ApuStandingBy(r);
            if (on > 0.5 || standby > 0.5) return 1;
            return Known(on, standby) ? 0 : double.NaN;
        }),
        ["FO_AUX_PUMP_1_ON"] = Lamps(v => Lit(v[0]), "MD11_OVHD_HYD_AUX_PUMP_1_ON_LT"),
        ["FO_IGNITION_SELECTED"] = Lamps(v => Lit(v[0]) || Lit(v[1]), "MD11_OVHD_ENG_A_LT", "MD11_OVHD_ENG_B_LT"),
        ["FO_IGNITION_OFF"] = Lamps(v => Lit(v[0]), "MD11_OVHD_ENG_IGN_OFF_LT"),
        ["FO_PACKS_OFF"] = Lamps(v => v.All(Lit),
            "MD11_OVHD_PNEU_PACK_1_OFF_LT", "MD11_OVHD_PNEU_PACK_2_OFF_LT", "MD11_OVHD_PNEU_PACK_3_OFF_LT"),
        ["FO_ECON_ON"] = Lamps(v => !Lit(v[0]), "MD11_OVHD_PNEU_ECON_OFF_LT"),
        ["FO_HYD_TEST_RUNNING"] = Lamps(v => Lit(v[0]), "MD11_OVHD_HYD_TEST_LT"),
        ["FO_ANTI_ICE_OFF"] = Lamps(v => !v.Any(Lit),
            "MD11_OVHD_AICE_ENG1_ON_LT", "MD11_OVHD_AICE_ENG2_ON_LT", "MD11_OVHD_AICE_ENG3_ON_LT",
            "MD11_OVHD_AICE_WING_ON_LT", "MD11_OVHD_AICE_TAIL_ON_LT"),
        ["FO_WING_ANTI_ICE_OFF"] = Lamps(v => !Lit(v[0]), "MD11_OVHD_AICE_WING_ON_LT"),
        ["FO_IRS_ALIGNED"] = new(new[] { "MD11_OVHD_IRS_1_KB", "MD11_OVHD_IRS_2_KB", "MD11_OVHD_IRS_3_KB",
                                         "MD11_OVHD_IRS_1_LT", "MD11_OVHD_IRS_2_LT", "MD11_OVHD_IRS_3_LT" }
                                 .Concat(PowerInputs).ToArray(), r =>
        {
            if (!Powered(r)) return double.NaN;
            var sw = new[] { r("MD11_OVHD_IRS_1_KB"), r("MD11_OVHD_IRS_2_KB"), r("MD11_OVHD_IRS_3_KB") };
            var lt = new[] { r("MD11_OVHD_IRS_1_LT"), r("MD11_OVHD_IRS_2_LT"), r("MD11_OVHD_IRS_3_LT") };
            if (!Known(sw) || !Known(lt)) return double.NaN;
            return B(sw.All(s => Pos(s, 1)) && !lt.Any(Lit));                      // NAV, NAV OFF dark
        }),
        ["FO_EXTERIOR_PARKED"] = new(new[] { "MD11_OVHD_LTS_LDG_L_SW", "MD11_OVHD_LTS_LDG_R_SW", "MD11_OVHD_LTS_NOSE_SW",
                                             "MD11_OVHD_LTS_HI_INT_LT", "MD11_OVHD_LTS_BCN_LT", "MD11_OVHD_LTS_LOGO_ON_LT",
                                             "MD11_OVHD_LTS_RWY_TURNOFF_L_LT", "MD11_OVHD_LTS_RWY_TURNOFF_R_LT",
                                             "MD11_OVHD_LTS_NAV_LT" }.Concat(PowerInputs).ToArray(), r =>
        {
            if (!Powered(r)) return double.NaN;
            var v = new[] { r("MD11_OVHD_LTS_LDG_L_SW"), r("MD11_OVHD_LTS_LDG_R_SW"), r("MD11_OVHD_LTS_NOSE_SW"),
                            r("MD11_OVHD_LTS_HI_INT_LT"), r("MD11_OVHD_LTS_BCN_LT"), r("MD11_OVHD_LTS_LOGO_ON_LT"),
                            r("MD11_OVHD_LTS_RWY_TURNOFF_L_LT"), r("MD11_OVHD_LTS_RWY_TURNOFF_R_LT"), r("MD11_OVHD_LTS_NAV_LT") };
            if (!Known(v)) return double.NaN;
            return B(Pos(v[0], 0) && Pos(v[1], 0) && Pos(v[2], 0)      // landing retracted, nose off
                     && Lit(v[3]) && Lit(v[4])                         // strobes/beacon OFF legends lit
                     && !Lit(v[5]) && !Lit(v[6]) && !Lit(v[7])         // logo, turnoffs off
                     && !Lit(v[8]));                                    // nav ON (OFF legend dark)
        }),

        // ---- switches / exports ----
        ["FO_WXR_OFF"] = Vars(v => v[0] > 0.5, TFDiMD11Definition.FoWxrOffReadKey),
        ["FO_FUEL_SWITCHES_OFF"] = Vars(v => v.All(x => Pos(x, 0)), "MD11_THR_L_FUEL_SW", "MD11_THR_C_FUEL_SW", "MD11_THR_R_FUEL_SW"),
        ["FO_START_SWITCHES_IN"] = Vars(v => v.All(x => Pos(x, 0)), "MD11_THR_L_START_SW", "MD11_THR_C_START_SW", "MD11_THR_R_START_SW"),
        ["FO_IRS_NAV"] = Vars(v => v.All(x => Pos(x, 1)), "MD11_OVHD_IRS_1_KB", "MD11_OVHD_IRS_2_KB", "MD11_OVHD_IRS_3_KB"),
        ["FO_IRS_OFF"] = Vars(v => v.All(x => Pos(x, 0)), "MD11_OVHD_IRS_1_KB", "MD11_OVHD_IRS_2_KB", "MD11_OVHD_IRS_3_KB"),
        ["FO_FLAPS_UP"] = Vars(v => Md11FoSwitching.FlapDetentIndex(v[0]) == 0, "MD11_FLAP_LATCH"),
        ["FO_FLAPS_DAF"] = Vars(v => Md11FoSwitching.FlapDetentIndex(v[0]) == 2, "MD11_FLAP_LATCH"),
        ["FO_GEAR_DOWN"] = Vars(v => Md11GearLever.IsDown(v[0]), "MD11_MIP_GEAR_SW"),
        ["FO_GEAR_UP"] = Vars(v => v[0] < 5, "MD11_MIP_GEAR_SW"),
        // The lever AND the legs (FO-13): what the read-only gear checks and the gear read-back lines read.
        [Md11GearConfirmation.UpField] = new(Md11GearConfirmation.Inputs.ToArray(), r => Md11GearConfirmation.UpValue(r)),
        [Md11GearConfirmation.DownField] = new(Md11GearConfirmation.Inputs.ToArray(), r => Md11GearConfirmation.DownValue(r)),
        ["FO_FUEL_DUMP_SAFE"] = Vars(v => Pos(v[0], 0) && Pos(v[1], 0) && !Lit(v[2]),
            "MD11_OVHD_FUEL_DUMP_GRD", "MD11_OVHD_FUEL_DUMP_BT", "MD11_OVHD_FUEL_DUMP_LT"),
        ["FO_MANF_DRAIN_SAFE"] = Vars(v => Pos(v[0], 0) && !Lit(v[1]), "MD11_OVHD_FUEL_MANF_DRAIN_GRD", "MANF_DRAIN_LT"),
        ["FO_LANDING_LIGHTS_ON"] = Vars(v => Pos(v[0], 2) && Pos(v[1], 2), "MD11_OVHD_LTS_LDG_L_SW", "MD11_OVHD_LTS_LDG_R_SW"),
        ["FO_LANDING_LIGHTS_OFF"] = Vars(v => v[0] < 1.5 && v[1] < 1.5, "MD11_OVHD_LTS_LDG_L_SW", "MD11_OVHD_LTS_LDG_R_SW"),
        ["FO_LANDING_LIGHTS_RETRACTED"] = Vars(v => Pos(v[0], 0) && Pos(v[1], 0), "MD11_OVHD_LTS_LDG_L_SW", "MD11_OVHD_LTS_LDG_R_SW"),
        ["FO_SPOILERS_ARMED"] = Vars(v => Pos(v[0], 1), Md11SpeedbrakeSystem.ArmKey),
        ["FO_SPOILERS_DOWN"] = Vars(v => Pos(v[0], 0), Md11SpeedbrakeSystem.ArmKey),
        ["FO_WINDSHIELD_ON"] = Vars(v => Pos(v[0], 1) && Pos(v[1], 1) && Pos(v[2], 0) && Pos(v[3], 0),
            "MD11_OVHD_WNDSHLD_AICE_L_BT", "MD11_OVHD_WNDSHLD_AICE_R_BT", "MD11_OVHD_WNDSHLD_AICE_BT", "MD11_OVHD_WNDSHLD_AICE_DEFOG_BT"),
        ["FO_WINDSHIELD_OFF"] = Vars(v => Pos(v[0], 0) && Pos(v[1], 0) && Pos(v[2], 1),
            "MD11_OVHD_WNDSHLD_AICE_L_BT", "MD11_OVHD_WNDSHLD_AICE_R_BT", "MD11_OVHD_WNDSHLD_AICE_DEFOG_BT"),
        ["FO_CARGO_TEMPS_OFF"] = Vars(v => Pos(v[0], 0) && Pos(v[1], 0), "MD11_OVHD_PNEU_FWD_CARGO_TEMP", "MD11_OVHD_PNEU_AFT_CARGO_TEMP"),
        ["FO_EVAC_ARMED_GUARDED"] = Vars(v => Pos(v[0], 1) && Pos(v[1], 0), "MD11_AOVHD_EVAC_SW", "MD11_AOVHD_EVAC_GRD"),
        ["FO_GPWS_NORMAL_GUARDED"] = Vars(v => Pos(v[0], 1) && Pos(v[1], 0), "MD11_AOVHD_GPWS_SW", "MD11_AOVHD_GPWS_GRD"),
        ["FO_APU_OFF"] = Vars(v => v[0] < 0.5 || v[0] > 2.5, "MD11_APU_STATE"),              // off or stopping
        ["FO_APU_RUNNING"] = Vars(v => Pos(v[0], 2), "MD11_APU_STATE"),
        ["FO_AUTO_FLIGHT_ON"] = Vars(v => Md11FoSwitching.AutoFlightOn(v[0], v[1]),
            Md11AutopilotEngage.ApStateKey, Md11AutopilotEngage.AtsStateKey),
        ["FO_START_AIR_READY"] = Vars(v => Pos(v[0], 2) && Pos(v[1], 1), "MD11_APU_STATE", "MD11_OVHD_PNEU_APU_BLEED_BT"),
        ["FO_ENGINES_STOPPED"] = Vars(v => v.All(x => x < Md11FoSwitching.EngineStoppedN2), "FO_ENG1_N2", "FO_ENG2_N2", "FO_ENG3_N2"),
        ["FO_ENG3_START_CUTOUT"] = Vars(v => Pos(v[0], 0) && v[1] >= 45, "MD11_THR_R_START_SW", "FO_ENG3_N2"),
    };

    internal static IReadOnlyCollection<string> SyntheticKeys { get; } =
        Synthetics.Keys.Concat(new[] { "FO_ENG1_N2", "FO_ENG2_N2", "FO_ENG3_N2", "FO_DAF_TAKEOFF" }).ToArray();

    internal static IReadOnlyCollection<string> SyntheticInputs { get; } =
        Synthetics.Values.SelectMany(s => s.Inputs).Append("MD11_DIALAFLAP_WHEEL_RNG").Distinct().ToArray();

    /// <summary>Pure computation of one synthetic field (tests drive it with a dictionary).</summary>
    internal static double Compute(string field, Func<string, double> read, int takeoffFlaps = -1)
    {
        if (field == "FO_DAF_TAKEOFF")
        {
            if (!Md11FoSwitching.IsDialAFlapDegrees(takeoffFlaps)) return double.NaN;
            double wheel = read("MD11_DIALAFLAP_WHEEL_RNG");
            return double.IsNaN(wheel) ? double.NaN : B(Math.Abs(wheel - Md11FoSwitching.DialRawFor(takeoffFlaps)) <= 1.0);
        }
        return Synthetics.TryGetValue(field, out var s) ? s.Compute(read) : double.NaN;
    }

    private double Raw(string key) => key switch
    {
        "FO_ENG1_N2" => Eng1N2,
        "FO_ENG2_N2" => Eng2N2,
        "FO_ENG3_N2" => Volatile.Read(ref _eng3N2),
        _ => Sc?.GetCachedVariableValue(key) ?? double.NaN,
    };

    protected override bool TryGetSyntheticValue(string field, out double value)
    {
        switch (field)
        {
            case "FO_ENG1_N2": value = Eng1N2; return true;
            case "FO_ENG2_N2": value = Eng2N2; return true;
            case "FO_ENG3_N2": value = Volatile.Read(ref _eng3N2); return true;
            case "FO_DAF_TAKEOFF": value = Compute(field, Raw, GetTakeoffFlaps()); return true;
        }
        if (Synthetics.ContainsKey(field)) { value = Compute(field, Raw); return true; }
        value = double.NaN;
        return false;
    }
}
