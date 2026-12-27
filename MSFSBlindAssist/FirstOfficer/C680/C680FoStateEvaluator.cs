using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.Generic;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// The Citation Sovereign+ First Officer's reading of the aircraft. Every field is one of the definition's own
/// variable keys, read from the SimConnect cache; a control only one simulator has is read by the running
/// simulator's key (<see cref="SkywardC680Definition.SimKey"/>, [C680-18]). The definition keeps most readouts
/// OnRequest, so the ones a flow waits on are polled each second by the First Officer window
/// (<see cref="OnRequestPollFields"/>, taken from the definition's own update frequencies, never a list).
/// NaN until read, never 0.
///
/// The synthetic <c>FO_*</c> fields are the checks no single variable answers, each NaN while any input is
/// unread. Constructed parameterless (the sweeps build every evaluator by reflection); the profile attaches
/// the definition.
/// </summary>
public sealed class C680FoStateEvaluator : LVarStateEvaluator
{
    private SkywardC680Definition? _def;

    /// <summary>The live definition: the running simulator's keys and each variable's update frequency.</summary>
    public void Attach(SkywardC680Definition def) => _def = def;

    // ---- synthetic fields ----
    public const string BattsOnField = "FO_BATTS_ON";
    public const string BattsOffField = "FO_BATTS_OFF";
    public const string AvionicsOnField = "FO_AVN_ON";
    public const string AvionicsOffField = "FO_AVN_OFF";
    public const string ElecNormField = "FO_ELEC_NORM";
    /// <summary>A source beside the batteries is on line: the APU generator, external power or an engine generator.</summary>
    public const string PowerSourceField = "FO_POWER_SOURCE";
    public const string ApuRunningField = "FO_APU_RUNNING";
    public const string ApuStoppedField = "FO_APU_STOPPED";
    public const string ApuGenOnLineField = "FO_APU_GEN_ON_LINE";
    public const string LeftRunField = "FO_RUN_L";
    public const string RightRunField = "FO_RUN_R";
    public const string RunBothStopField = "FO_RUN_BOTH_STOP";
    public const string LeftRunningField = "FO_ENG_L_RUNNING";
    public const string RightRunningField = "FO_ENG_R_RUNNING";
    public const string EnginesRunningField = "FO_ENGINES_RUNNING";
    public const string EnginesStoppedField = "FO_ENGINES_STOPPED";
    public const string LeftN2Field = "FO_N2_L";
    public const string RightN2Field = "FO_N2_R";
    public const string GensOnLineField = "FO_GENS_ON_LINE";
    public const string LandingLightsOnField = "FO_LDG_LIGHTS_ON";
    public const string LandingLightsOffField = "FO_LDG_LIGHTS_OFF";
    /// <summary>Both landing lights and the recognition light off: After Landing's one line for all three.</summary>
    public const string LandingRecogOffField = "FO_LDG_RECOG_OFF";
    public const string RecogTaxiOnField = "FO_RECOG_TAXI_ON";
    public const string RecogTaxiOffField = "FO_RECOG_TAXI_OFF";
    public const string ExteriorLightsOffField = "FO_EXT_LIGHTS_OFF";
    public const string PitotOnField = "FO_PITOT_ON";
    public const string PitotOffField = "FO_PITOT_OFF";
    public const string WingAntiIceOffField = "FO_WING_AI_OFF";
    public const string AntiIceOffField = "FO_ANTI_ICE_OFF";
    public const string SignsOnField = "FO_SIGNS_ON";
    public const string SignsOffField = "FO_SIGNS_OFF";
    public const string BleedNormField = "FO_BLEED_NORM";
    public const string GearDownLockedField = "FO_GEAR_DOWN_LOCKED";
    public const string GearUpField = "FO_GEAR_UP";
    public const string SpeedbrakeRetractedField = "FO_SPEEDBRAKE_RET";
    public const string ThrottlesIdleField = "FO_THROTTLES_IDLE";
    public const string YawDamperOffField = "FO_YD_OFF";
    public const string AutopilotOffField = "FO_AP_OFF";
    public const string TakeoffFlapsField = "FO_FLAPS_TAKEOFF";
    /// <summary>Parked: on the ground with both engines stopped (FO-25).</summary>
    public const string ParkedField = "FO_PARKED";
    /// <summary>The bus tie open: each generator on its own side.</summary>
    public const string BusTieOpenField = "FO_BUS_TIE_OPEN";
    /// <summary>Flaps at a takeoff setting and the speedbrakes retracted.</summary>
    public const string TakeoffConfigField = "FO_TAKEOFF_CONFIG";
    /// <summary>Both reverser doors stowed (the vendor's 0, or -1 overstowed).</summary>
    public const string ReversersStowedField = "FO_REVERSERS_STOWED";
    /// <summary>The stabilizer inside the takeoff band the EIS TRIM gauge paints (<see cref="C680Trim"/>).</summary>
    public const string StabInBandField = "FO_STAB_IN_BAND";
    /// <summary>Aileron and rudder trim both at zero.</summary>
    public const string TrimsZeroField = "FO_TRIMS_ZERO";
    /// <summary>Both engines running with the throttles at idle for <see cref="C680IdleTimer.CoolSeconds"/>.</summary>
    public const string IdleCooledField = "FO_IDLE_COOLED";
    /// <summary>The PFD minimums set: baro or radio, anything but Off (<see cref="SkywardC680Definition.MinimumsModeKey"/>).
    /// Off, the aircraft has no minimums to call (flight 2026-12-10: Off, and no height call-outs).</summary>
    public const string MinimumsSetField = "FO_MINIMUMS_SET";

    /// <summary><see cref="MinimumsSetField"/> from the minimums mode: 1 for baro or radio, 0 for Off, NaN unread. Pure.</summary>
    internal static double MinimumsSet(double mode) => One(mode, v => v > 0.5);

    // ---- from the CAS the pilot's PFD shows (C680CasMonitor): NaN while the CAS is not read ----
    /// <summary>The cabin door closed: the CAS shows no CABIN DOOR OPEN caution (the aircraft's own door sensing).</summary>
    public const string CabinDoorClosedField = "FO_CABIN_DOOR_CLOSED";
    /// <summary>Pitot static heat working: the CAS shows no P/S COLD advisory (it clears about 0.25 s after both
    /// buttons go on, measured 2026-12-16).</summary>
    public const string PitotColdClearField = "FO_PS_COLD_CLEAR";
    /// <summary>The autopilot's own self-test passed: the CAS shows no AP FAIL advisory (measured 2026-12-16: it clears
    /// about 15 s after power-up when the vendor's test passes, and stays when it fails).</summary>
    public const string ApFailClearField = "FO_AP_FAIL_CLEAR";

    // ---- from the altimeter rows ----
    /// <summary>Pilot, copilot and standby altimeters agree within <see cref="AltimeterAgreeHpa"/>.</summary>
    public const string AltimetersAgreeField = "FO_ALTIMETERS_AGREE";
    public const double AltimeterAgreeHpa = 1;
    private static readonly string[] Altimeters = { "C680_BARO_1", "C680_BARO_2", "C680_SAI_BARO" };

    // ---- from the avionics bus (SkywardC680Definition.AvionicsBusValue): NaN until read ----
    /// <summary>The traffic system at TA/RA: the touchscreen's traffic mode "Auto" (<see cref="C680AvionicsSettings"/>).</summary>
    public const string TrafficTaRaField = "FO_TCAS_TA_RA";
    /// <summary>The transponder at Altitude AND the traffic mode TA/RA: the Line Up line.</summary>
    public const string TransponderTaRaField = "FO_XPDR_TA_RA";
    /// <summary>The transponder at Standby with code 0000: the Parking line.</summary>
    public const string TransponderParkedField = "FO_XPDR_PARKED";
    /// <summary>The transponder state rows' values, as the definition's Transponder Mode row names them.</summary>
    private static int XpdrStandby => C680FoProcedures.XpdrStandby;
    private static int XpdrAltitude => C680FoProcedures.XpdrAltitude;

    /// <summary>
    /// The FMS can be followed: the crew seat's PFD has the FMS as its nav source and the FMS has an active leg
    /// ([FOC-10]). Only then does Line Up press NAV: on LOC1 the same press armed the localizer (parked at TJSJ
    /// 2026-12-17, "Lateral: ROL, LOC armed"), on the FMS it gave "Lateral: FMS".
    /// </summary>
    public const string FmsNavReadyField = "FO_FMS_NAV_READY";

    /// <summary>1 when the nav source is a GPS/FMS one (2 or 3) and the active leg has a distance, 0 when not, NaN while either is unread. Pure.</summary>
    internal static double FmsNavReady(double navSource, double legMetres)
        => double.IsNaN(navSource) || double.IsNaN(legMetres) ? double.NaN : navSource > 1.5 && legMetres > 0 ? 1 : 0;

    /// <summary>Tests only: answers the CAS texts in place of the CAS monitor (null: not read).</summary>
    internal Func<IReadOnlyList<string>?>? CasOverride { get; set; }
    /// <summary>Tests only: answers an avionics bus topic in place of the MFD view.</summary>
    internal Func<string, string?>? BusOverride { get; set; }

    /// <summary>The CAS texts shown now; null while the CAS is not read.</summary>
    public IReadOnlyList<string>? CasTexts => CasOverride != null ? CasOverride() : _def?.CasTextsNow;

    /// <summary>The aircraft's own flap speeds, limits and V2 ([FOC-11]); null while not read.</summary>
    public C680FlapNumbers? FlapNumbers => _def?.FlapNumbersNow();

    /// <summary>An avionics bus value as text; null until read.</summary>
    public string? Bus(string topic) => BusOverride != null ? BusOverride(topic) : _def?.AvionicsBusValue(topic);

    /// <summary>1 when no shown CAS message starts with <paramref name="message"/>, 0 when one does, NaN unread. Pure.</summary>
    internal static double CasAbsent(IReadOnlyList<string>? shown, string message)
        => shown == null ? double.NaN : shown.Any(t => t.StartsWith(message, StringComparison.OrdinalIgnoreCase)) ? 0 : 1;

    /// <summary>1 when the three altimeters agree within <see cref="AltimeterAgreeHpa"/>, 0 when not, NaN while any is
    /// unread. Pure.</summary>
    internal static double AltimetersAgree(double pilot, double copilot, double standby)
    {
        if (double.IsNaN(pilot) || double.IsNaN(copilot) || double.IsNaN(standby)) return double.NaN;
        double max = Math.Max(pilot, Math.Max(copilot, standby)), min = Math.Min(pilot, Math.Min(copilot, standby));
        return max - min <= AltimeterAgreeHpa ? 1 : 0;
    }

    /// <summary>The traffic mode's value for TA/RA: the touchscreen's own "Auto" (<see cref="C680AvionicsSettings.TrafficModes"/>).</summary>
    internal static string TrafficAuto => C680AvionicsSettings.TrafficModes[C680AvionicsSettings.TrafficAutoIndex];

    /// <summary>1 for the traffic mode at TA/RA, 0 for another mode, NaN unread. Pure.</summary>
    internal static double TrafficTaRa(string? mode) => mode == null ? double.NaN : string.Equals(mode, TrafficAuto, StringComparison.Ordinal) ? 1 : 0;

    /// <summary>A row's value in the definition's own words ("Alt" for the transponder at 4, "1" for flaps 1); null
    /// when the definition does not name it.</summary>
    public string? Describe(string key, double value)
        => _def != null && !double.IsNaN(value) && _def.GetVariables().TryGetValue(key, out var d)
           && d.ValueDescriptions.TryGetValue(Math.Round(value), out var words) ? words : null;

    /// <summary>A trim within this many percent of zero reads zero.</summary>
    public const double TrimZeroPercent = 0.5;
    /// <summary>A reverser door at or below this reads stowed (0 stowed, -1 overstowed, 100 deployed).</summary>
    public const double ReverserStowedMax = 0.5;

    /// <summary>The definition row that sets the pitch trim; the row it reads back is the trim reading.</summary>
    public const string PitchTrimSetKey = "C680_TRIM_PITCH_SET";

    /// <summary>How long the engines have been at idle, fed by the automation layer each update.</summary>
    public C680IdleTimer IdleTimer { get; } = new();
    /// <summary>The stock ground state, from the shared base variables ([C680-22]).</summary>
    public const string OnGroundField = "SIM_ON_GROUND";

    /// <summary>The APU's RPM from which it is running: "APU RPM: 100%", allowing for the gauge's rounding.</summary>
    public const double ApuRunningRpm = 95;
    /// <summary>An engine or APU turning slower than this is stopped.</summary>
    public const double StoppedPercent = 5;
    /// <summary>A lever at or below this percentage is at its stop.</summary>
    public const double LeverStopPercent = 2;
    /// <summary>A gear leg at or below this percentage is up.</summary>
    public const double GearUpPercent = 1;

    private static readonly string[] Batts = { "C680_BATT_L", "C680_BATT_R" };
    private static readonly string[] Avionics = { "C680_AVN_L", "C680_AVN_R" };
    private static readonly string[] Elec = { "C680_ELEC_L", "C680_ELEC_R" };
    private static readonly string[] LandingLights = { "C680_LDG_L", "C680_LDG_R" };
    private static readonly string[] LandingRecog = { "C680_LDG_L", "C680_LDG_R", "C680_RECOG" };
    private static readonly string[] RecogTaxi = { "C680_RECOG", "C680_TAXI" };
    private static readonly string[] ExteriorLights = { "C680_LDG_L", "C680_LDG_R", "C680_TAXI", "C680_RECOG", "C680_PULSE", "C680_ANTI_COLL", "C680_WING_LT", "C680_TAIL_FLOOD" };
    private static readonly string[] Pitot = { "C680_PITOT_L", "C680_PITOT_R" };
    private static readonly string[] WingAntiIce = { "C680_AI_WING_L", "C680_AI_WING_R" };
    private static readonly string[] AntiIce = { "C680_PITOT_L", "C680_PITOT_R", "C680_AI_WING_L", "C680_AI_WING_R", "C680_AI_ENG_L", "C680_AI_ENG_R" };
    private static readonly string[] Signs = { "C680_SEAT_BELTS", "C680_PAX_SAFETY" };
    private static readonly string[] Bleeds = { "C680_BLEED_L", "C680_BLEED_R", "C680_PRESS_SRC" };
    private static readonly string[] GearLocks = { "C680_GEAR_LOCK_C", "C680_GEAR_LOCK_L", "C680_GEAR_LOCK_R" };
    private static readonly string[] GearLegs = { "C680_GEAR_C", "C680_GEAR_L", "C680_GEAR_R" };
    private static readonly string[] Throttles = { "C680_THR_L", "C680_THR_R" };

    /// <summary>The definition keys the synthetic fields read (the 2024 names; <see cref="Key"/> gives the running simulator's).</summary>
    private static readonly string[] ReadKeys = Batts.Concat(Avionics).Concat(Elec).Concat(ExteriorLights)
        .Concat(AntiIce).Concat(Signs).Concat(Bleeds).Concat(GearLocks).Concat(GearLegs).Concat(Throttles).Concat(new[]
        {
            "C680_APU_RPM", "C680_APU_GEN_ON", "C680_EXT_PWR_ON", "C680_GEN_L_ON", "C680_GEN_R_ON",
            "C680_RUN_L", "C680_RUN_R", "C680_COMB_L", "C680_COMB_R", "C680_N2_L", "C680_N2_R",
            "C680_STARTER_L_ON", "C680_STARTER_R_ON", "C680_GEAR", "C680_SPEEDBRAKE", "C680_AP_YD", "C680_AP_MASTER",
            "C680_FLAPS", "C680_APU_KNOB", "C680_STBY_PWR", "C680_EMER_LTS", "C680_INTERIOR", "C680_CROSSFEED",
            "C680_PARK_BRAKE", "C680_CONTROL_LOCK", "C680_MAX_COOL", "C680_APU_BLEED", "C680_APU_GEN", "C680_STBY_LED_G",
            "C680_BATT_L_V", "C680_BATT_R_V", "C680_NAV_LT", "C680_BUS_TIE_CONN", "C680_ANTISKID", "C680_RB_POWERED",
            "C680_REV_L_DOOR", "C680_REV_R_DOOR", "C680_TRIM_AIL", "C680_TRIM_RUD", "C680_PARK_BRAKE_STATE", OnGroundField,
            SkywardC680Definition.MinimumsModeKey,
            // The read-backs' and the tests' reads: the altimeters, the transponder, fuel, cabin pressure, the test lamps.
            "C680_BARO_1", "C680_BARO_2", "C680_SAI_BARO", "C680_XPDR_STATE", "C680_XPDR_CODE", "C680_FUEL_TOTAL_LB",
            "C680_CABIN_ALT", "C680_CABIN_RATE", "C680_HYD_QTY", "C680_OXY_L_PSI", "C680_OXY_R_PSI", "C680_OXY_TWO", "C680_OAT",
            "C680_CVR_IND", "C680_APU_FIRE", "C680_AP_FD_L", "C680_AP_FD_R",
            // Line Up's NAV press ([FOC-10]): the NAV row, both PFDs' nav sources, the FMS's active leg.
            "C680_AP_NAV", SkywardC680Definition.NavSourceKey(1), SkywardC680Definition.NavSourceKey(2), SkywardC680Definition.FmsLegDistanceKey,
            SkywardC680Definition.DecisionAltitudeKey, SkywardC680Definition.DecisionHeightKey,
        }).Distinct().ToArray();

    // The pitch trim's reading: the row the definition's own pitch trim set reads back. Null until attached.
    private string? PitchTrimKey
        => _def != null && _def.GetVariables().TryGetValue(PitchTrimSetKey, out var set) && set.CurrentValueSourceKey.Length > 0
            ? set.CurrentValueSourceKey : null;

    /// <summary>The row that reads the stabilizer trim in degrees; null until attached.</summary>
    internal string? PitchTrimReadingKey => PitchTrimKey;

    /// <summary>Both batteries at or above the checklist's "MINIMUM 24 VOLTS".</summary>
    public const string BatteryVoltsField = "FO_BATT_VOLTS_OK";
    public const double MinimumBatteryVolts = 24;
    /// <summary>External power off line.</summary>
    public const string ExternalPowerOffField = "FO_EXT_PWR_OFF";
    /// <summary>Airborne: the stock ground state reads off.</summary>
    public const string AirborneField = "FO_AIRBORNE";

    /// <summary>Whether the running simulator's model has the circuit breakers: the MSFS 2020 package has none.</summary>
    public bool HasBreakers => _def?.RunningSim != C680Sim.Fs2020;

    /// <summary>The running simulator's key of a definition key.</summary>
    public string Key(string fs2024Key) => _def?.SimKey(fs2024Key) ?? fs2024Key;

    /// <summary>
    /// The read keys the definition does not stream (its OnRequest readouts), in the running simulator's names.
    /// Empty until the definition is attached.
    /// </summary>
    public override IReadOnlyList<string> OnRequestPollFields
    {
        get
        {
            if (_def == null) return Array.Empty<string>();
            var vars = _def.GetVariables();
            return ReadKeys.Concat(PitchTrimKey is { } trim ? new[] { trim } : Array.Empty<string>()).Select(Key)
                .Where(k => vars.TryGetValue(k, out var d) && d.UpdateFrequency == UpdateFrequency.OnRequest)
                .Distinct().ToArray();
        }
    }

    /// <summary>Tests only: answers a 2024 key's value in place of the SimConnect cache.</summary>
    internal Func<string, double>? ReadOverride { get; set; }

    private double Read(string fs2024Key) => ReadOverride?.Invoke(fs2024Key) ?? Sc?.GetCachedVariableValue(Key(fs2024Key)) ?? double.NaN;

    protected override bool TryGetSyntheticValue(string field, out double value)
    {
        switch (field)
        {
            case BattsOnField: value = AllOf(Batts, v => v > 0.5); return true;
            case BattsOffField: value = AllOf(Batts, v => v < 0.5); return true;
            case AvionicsOnField: value = AllOf(Avionics, v => v > 0.5); return true;
            case AvionicsOffField: value = AllOf(Avionics, v => v < 0.5); return true;
            case ElecNormField: value = AllOf(Elec, v => v > 0.5); return true;
            case BatteryVoltsField: value = AllOf(new[] { "C680_BATT_L_V", "C680_BATT_R_V" }, v => v >= MinimumBatteryVolts); return true;
            case ExternalPowerOffField: value = One(Read("C680_EXT_PWR_ON"), v => v < 0.5); return true;
            case AirborneField: value = One(Read(OnGroundField), v => v < 0.5); return true;
            case PowerSourceField:
                value = AnyOf(new[] { "C680_APU_GEN_ON", "C680_EXT_PWR_ON", "C680_GEN_L_ON", "C680_GEN_R_ON" });
                return true;
            case ApuRunningField: value = One(Read("C680_APU_RPM"), rpm => rpm >= ApuRunningRpm); return true;
            case ApuStoppedField: value = One(Read("C680_APU_RPM"), rpm => rpm < StoppedPercent); return true;
            case ApuGenOnLineField: value = One(Read("C680_APU_GEN_ON"), v => v > 0.5); return true;
            case LeftRunField: value = One(Read("C680_RUN_L"), v => v > 0.5); return true;
            case RightRunField: value = One(Read("C680_RUN_R"), v => v > 0.5); return true;
            case RunBothStopField: value = AllOf(new[] { "C680_RUN_L", "C680_RUN_R" }, v => v < 0.5); return true;
            case LeftRunningField: value = Running("C680_COMB_L", "C680_STARTER_L_ON"); return true;
            case RightRunningField: value = Running("C680_COMB_R", "C680_STARTER_R_ON"); return true;
            case EnginesRunningField:
                value = Both(Running("C680_COMB_L", "C680_STARTER_L_ON"), Running("C680_COMB_R", "C680_STARTER_R_ON"),
                    (l, r) => l > 0.5 && r > 0.5);
                return true;
            case EnginesStoppedField:
                value = AllOf(new[] { "C680_N2_L", "C680_N2_R" }, n2 => n2 < StoppedPercent);
                return true;
            case LeftN2Field: value = Read("C680_N2_L"); return true;
            case RightN2Field: value = Read("C680_N2_R"); return true;
            case GensOnLineField: value = AllOf(new[] { "C680_GEN_L_ON", "C680_GEN_R_ON" }, v => v > 0.5); return true;
            case LandingLightsOnField: value = AllOf(LandingLights, v => v > 0.5); return true;
            case LandingLightsOffField: value = AllOf(LandingLights, v => v < 0.5); return true;
            case LandingRecogOffField: value = AllOf(LandingRecog, v => v < 0.5); return true;
            case RecogTaxiOnField: value = AllOf(RecogTaxi, v => v > 0.5); return true;
            case RecogTaxiOffField: value = AllOf(RecogTaxi, v => v < 0.5); return true;
            case ExteriorLightsOffField: value = AllOf(ExteriorLights, v => v < 0.5); return true;
            case PitotOnField: value = AllOf(Pitot, v => v > 0.5); return true;
            case PitotOffField: value = AllOf(Pitot, v => v < 0.5); return true;
            case WingAntiIceOffField: value = AllOf(WingAntiIce, v => v < 0.5); return true;
            case AntiIceOffField: value = AllOf(AntiIce, v => v < 0.5); return true;
            case SignsOnField: value = AllOf(Signs, v => v > 0.5); return true;
            case SignsOffField: value = AllOf(Signs, v => v < 0.5); return true;
            // NORM of both bleed knobs and of the pressurization source knob, as the definition's rows number it.
            case BleedNormField:
                value = Both(AllOf(new[] { "C680_BLEED_L", "C680_BLEED_R" }, v => Math.Abs(v - C680FoProcedures.BleedNorm) < 0.5),
                    One(Read("C680_PRESS_SRC"), v => Math.Abs(v - C680FoProcedures.PressSourceNorm) < 0.5), (bleeds, src) => bleeds > 0.5 && src > 0.5);
                return true;
            case GearDownLockedField:
                value = Both(One(Read("C680_GEAR"), v => v > 0.5), AllOf(GearLocks, v => v > 0.5), (h, l) => h > 0.5 && l > 0.5);
                return true;
            case GearUpField:
                value = Both(One(Read("C680_GEAR"), v => v < 0.5), AllOf(GearLegs, v => v <= GearUpPercent), (h, l) => h > 0.5 && l > 0.5);
                return true;
            case SpeedbrakeRetractedField: value = SpeedbrakesIn(); return true;
            case ThrottlesIdleField: value = AllOf(Throttles, v => v <= LeverStopPercent); return true;
            case YawDamperOffField: value = One(Read("C680_AP_YD"), v => v < 0.5); return true;
            case AutopilotOffField: value = One(Read("C680_AP_MASTER"), v => v < 0.5); return true;
            // Flaps 1 or 2: the two takeoff settings ("FLAP Selector: Set for Takeoff").
            case TakeoffFlapsField: value = One(Read("C680_FLAPS"), v => v > 0.5 && v < 2.5); return true;
            case ParkedField:
                value = Both(Read(OnGroundField), AllOf(new[] { "C680_N2_L", "C680_N2_R" }, n2 => n2 < StoppedPercent),
                    (ground, stopped) => ground > 0.5 && stopped > 0.5);
                return true;
            case BusTieOpenField: value = One(Read("C680_BUS_TIE_CONN"), v => v < 0.5); return true;
            case TakeoffConfigField:
                value = Both(One(Read("C680_FLAPS"), v => v > 0.5 && v < 2.5), SpeedbrakesIn(),
                    (flaps, speedbrake) => flaps > 0.5 && speedbrake > 0.5);
                return true;
            case ReversersStowedField: value = AllOf(new[] { "C680_REV_L_DOOR", "C680_REV_R_DOOR" }, v => v <= ReverserStowedMax); return true;
            case StabInBandField:
                value = PitchTrimKey is { } trim ? One(Read(trim), C680Trim.StabilizerInBand) : double.NaN;
                return true;
            case TrimsZeroField: value = AllOf(new[] { "C680_TRIM_AIL", "C680_TRIM_RUD" }, v => Math.Abs(v) <= TrimZeroPercent); return true;
            case IdleCooledField:
                value = C680IdleTimer.CooledOrStopped(IdleTimer.Cooled(Environment.TickCount64),
                    AllOf(new[] { "C680_N2_L", "C680_N2_R" }, n2 => n2 < StoppedPercent));
                return true;
            case MinimumsSetField: value = MinimumsSet(Read(SkywardC680Definition.MinimumsModeKey)); return true;
            case FmsNavReadyField:
                value = FmsNavReady(Read(SkywardC680Definition.NavSourceKey(C680Seat.PfdIndex(_def?.CurrentSeat ?? C680Seat.Side.Pilot))),
                    Read(SkywardC680Definition.FmsLegDistanceKey));
                return true;
            case CabinDoorClosedField: value = CasAbsent(CasTexts, CasMessage.CabinDoorOpen); return true;
            case PitotColdClearField: value = CasAbsent(CasTexts, CasMessage.PitotCold); return true;
            case ApFailClearField: value = CasAbsent(CasTexts, CasMessage.AutopilotFail); return true;
            case AltimetersAgreeField: value = AltimetersAgree(Read(Altimeters[0]), Read(Altimeters[1]), Read(Altimeters[2])); return true;
            case TrafficTaRaField: value = TrafficTaRa(Bus(BusTopic.TrafficMode)); return true;
            case TransponderTaRaField:
                value = Both(One(Read("C680_XPDR_STATE"), v => Math.Abs(v - XpdrAltitude) < 0.5), TrafficTaRa(Bus(BusTopic.TrafficMode)),
                    (alt, tcas) => alt > 0.5 && tcas > 0.5);
                return true;
            case TransponderParkedField:
                value = Both(One(Read("C680_XPDR_STATE"), v => Math.Abs(v - XpdrStandby) < 0.5), One(Read("C680_XPDR_CODE"), v => Math.Abs(v) < 0.5),
                    (stby, code) => stby > 0.5 && code > 0.5);
                return true;
        }

        // A definition key: the running simulator's own row.
        if (field.StartsWith("C680_", StringComparison.Ordinal))
        {
            value = Read(field);
            return true;
        }

        value = double.NaN;
        return false;
    }

    // The speedbrakes are judged from the Speedbrakes row alone (SPOILERS HANDLE POSITION, what "Speedbrakes: N
    // percent" says): it is the vendor plugin's OUTPUT, the one value the simulator deflects the panels from.
    // Never the lever L:var, which is the plugin's INPUT and holds two scales: 0 to 100 when the cockpit lever or a
    // BA write sets it, 0 to 1 when the plugin's own handler for the simulator's spoiler keys (SPOILERS_TOGGLE,
    // SPOILERS_ON, the axis; it intercepts them all) sets it. Measured in cruise 2026-12-18: a lever write of 40
    // gave lever 40, handle 40; SPOILERS_TOGGLE gave lever 0.98, handle 98; a lever write of 0 retracts both.
    private double SpeedbrakesIn() => SpeedbrakesIn(Read(SkywardC680Definition.SpeedbrakeKey));

    /// <summary>1 with the speedbrakes at their stop, 0 with them out, NaN unread. Pure.</summary>
    internal static double SpeedbrakesIn(double speedbrakePercent)
        => double.IsNaN(speedbrakePercent) ? double.NaN : speedbrakePercent <= LeverStopPercent ? 1 : 0;

    // Burning with the starter dropped out: the list's "ENGINE STARTER Button: Light Extinguished".
    private double Running(string combustionKey, string starterKey)
        => Both(Read(combustionKey), Read(starterKey), (burning, starter) => burning > 0.5 && starter < 0.5);

    private static double One(double v, Func<double, bool> test) => double.IsNaN(v) ? double.NaN : test(v) ? 1 : 0;

    /// <summary>The CAS messages the First Officer reads, in the aircraft's own words (its PFD CAS list, measured
    /// 2026-12-16; the vendor's EFB abnormal checklists name the same messages). A message is matched by its start, so
    /// P/S COLD reads whichever probes it lists ("P/S COLD L-R-STBY").</summary>
    public static class CasMessage
    {
        public const string CabinDoorOpen = "CABIN DOOR OPEN", PitotCold = "P/S COLD", AutopilotFail = "AP FAIL";
    }

    /// <summary>The avionics bus topics the First Officer reads (measured 2026-12-16): Working Title user settings the
    /// touchscreens set, under their own names (the traffic mode is the name <see cref="C680AvionicsSettings"/> writes).</summary>
    public static class BusTopic
    {
        public const string TrafficMode = C680AvionicsSettings.TrafficModeSetting, CabinAltitudeMode = "cabinAltitudeMode",
            CabinLandingAltitude = "cabinLandingAltitude";
    }

    // Every key read and true: NaN while any is unread (an unread input is not a pass).
    private double AllOf(IReadOnlyList<string> keys, Func<double, bool> test)
    {
        bool all = true;
        foreach (string key in keys)
        {
            double v = Read(key);
            if (double.IsNaN(v)) return double.NaN;
            all &= test(v);
        }
        return all ? 1 : 0;
    }

    // Any key on: 1 as soon as one reads on, 0 when all read off, NaN otherwise.
    private double AnyOf(IReadOnlyList<string> keys)
    {
        bool unread = false;
        foreach (string key in keys)
        {
            double v = Read(key);
            if (double.IsNaN(v)) unread = true;
            else if (v > 0.5) return 1;
        }
        return unread ? double.NaN : 0;
    }
}
