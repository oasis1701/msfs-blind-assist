using MSFSBlindAssist.FirstOfficer.Generic;
using C = MSFSBlindAssist.FirstOfficer.SynapticA220.A220FoControls;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// Reads Synaptic A220-300 state from the SimConnect cache for the First Officer. Every poll
/// field is a key <see cref="MSFSBlindAssist.Aircraft.SynapticA220Definition"/> registers
/// (pinned by A220FoProfileTests); most are OnRequest panel controls, polled onto the cache once
/// a second by the window. An unread field is NaN: no tick, no revert, and never "already set".
/// Engine N2 is the stock TURB ENG N2 the window pushes for every aircraft (FO_ENGn_N2), which
/// the A220's own hydraulic model reads (simvars.mdx, Hydraulics).
/// </summary>
public sealed class A220StateEvaluator : LVarStateEvaluator
{
    // Synthetic fields (composed here, never registered).
    public const string EnginesOff = "FO_ENGINES_OFF";
    public const string Eng1Running = "FO_ENG1_RUNNING";
    public const string Eng2Running = "FO_ENG2_RUNNING";
    public const string ApuRunning = "FO_APU_RUNNING";
    /// <summary>APU running with its bleed selected on: the start air the engine start needs.</summary>
    public const string StartAir = "FO_START_AIR";
    /// <summary>Something to carry the buses once the engine generators go: APU running with its
    /// generator selected on, or external power in use.</summary>
    public const string PowerSource = "FO_POWER_SOURCE";
    public const string GearUp = "FO_GEAR_UP";
    public const string GearDown = "FO_GEAR_DOWN";
    /// <summary>The APU stopped and its door closed (Power-off waits on it before the batteries).</summary>
    public const string ApuShutDown = "FO_APU_SHUT_DOWN";
    /// <summary>APU running with its generator selected on: what may take the buses before
    /// external power goes off.</summary>
    public const string ApuGenOn = "FO_APU_GEN_ON";
    /// <summary>Both engine run switches read ON (the Before takeoff card's two lines).</summary>
    public const string BothRunOn = "FO_BOTH_RUN_ON";
    /// <summary>The flap lever at a takeoff detent, 1 to 4.</summary>
    public const string TakeoffFlapsSet = "FO_TAKEOFF_FLAPS_SET";
    /// <summary>1 once both battery switches have been read (either way): Power-on waits for it
    /// before pressing a battery, because the definition TOGGLES them.</summary>
    public const string BatteriesRead = "FO_BATTERIES_READ";

    private static readonly string[] PollFields =
    {
        C.Battery1, C.Battery2, C.ExtPower, C.ExtPowerAvailable, C.GpuAttached,
        C.ApuSwitch, C.ApuRpm, C.ApuDoor, C.ApuGenOff, C.ApuBleedOff,
        C.Ptu, C.Acmp3A, C.Acmp3B, C.Acmp2B,
        C.LCowl, C.RCowl, C.Wing,
        C.StartMode, C.LEngRun, C.REngRun, C.LStarter, C.RStarter,
        C.NavLights, C.Beacon, C.Strobe, C.TaxiLights, C.LLanding, C.RLanding, C.NoseLanding,
        C.SeatBelts, C.NoPed, C.EmerLights, C.Dome,
        C.ParkBrake, C.NoseSteerOff, C.GearLever, C.GearExtended, C.FlapLever, C.OnGround,
    };

    public override IReadOnlyList<string> OnRequestPollFields => PollFields;

    /// <summary>SimBrief takeoff flaps as the lever detent, or -1 with no plan. The A220 lever's
    /// detents are its flap numbers (0-5, ECL SLAT_FLAP_LEVER_0..5); takeoff flap is 2 to 4 (the
    /// Synaptic EFB's takeoff-performance choice, solo guide 8.6), so anything else is refused.</summary>
    public int TakeoffFlapsDetent()
    {
        int f = GetTakeoffFlaps();
        return f is >= 2 and <= 4 ? f : -1;
    }

    /// <summary>1 when the engine is at idle and its start has finished: N2 at or above
    /// <see cref="C.EngineIdleN2"/> and the starter disengaged. NaN while either is unread.</summary>
    internal static double RunningFrom(double n2, double starter) =>
        double.IsNaN(n2) || double.IsNaN(starter) ? double.NaN
            : n2 >= C.EngineIdleN2 && starter < 0.5 ? 1.0 : 0.0;

    internal static double StoppedFrom(double n2a, double n2b) =>
        double.IsNaN(n2a) || double.IsNaN(n2b) ? double.NaN
            : n2a < C.EngineStoppedN2 && n2b < C.EngineStoppedN2 ? 1.0 : 0.0;

    internal static double ApuRunningFrom(double rpm) =>
        double.IsNaN(rpm) ? double.NaN : rpm >= C.ApuRunningRpm ? 1.0 : 0.0;

    /// <summary>APU generator power or external power: one source read on is enough with the other
    /// unread; both read off is 0; otherwise NaN.</summary>
    internal static double PowerSourceFrom(double apuRpm, double apuGenOff, double extInUse)
    {
        double apuGen = double.IsNaN(apuRpm) || double.IsNaN(apuGenOff) ? double.NaN
            : apuRpm >= C.ApuRunningRpm && apuGenOff < 0.5 ? 1.0 : 0.0;
        return AnyLit(apuGen, extInUse);
    }

    /// <summary>Gear up: lever up AND the gear fully retracted; down: lever down AND fully extended
    /// (GEAR TOTAL PCT EXTENDED, 0..1). NaN when either input is unread (FO-13).</summary>
    internal static double GearUpFrom(double lever, double extended) =>
        Both(lever, extended, (l, e) => l < 0.5 && e <= 0.01);

    internal static double GearDownFrom(double lever, double extended) =>
        Both(lever, extended, (l, e) => l >= 0.5 && e >= 0.99);

    protected override bool TryGetSyntheticValue(string field, out double value)
    {
        switch (field)
        {
            case EnginesOff:  value = StoppedFrom(Eng1N2, Eng2N2); return true;
            case Eng1Running: value = RunningFrom(Eng1N2, GetValue(C.LStarter)); return true;
            case Eng2Running: value = RunningFrom(Eng2N2, GetValue(C.RStarter)); return true;
            case ApuRunning:  value = ApuRunningFrom(GetValue(C.ApuRpm)); return true;
            case StartAir:
                value = Both(GetValue(C.ApuRpm), GetValue(C.ApuBleedOff),
                    (rpm, bleedOff) => rpm >= C.ApuRunningRpm && bleedOff < 0.5);
                return true;
            case PowerSource:
                value = PowerSourceFrom(GetValue(C.ApuRpm), GetValue(C.ApuGenOff), GetValue(C.ExtPower));
                return true;
            case GearUp:   value = GearUpFrom(GetValue(C.GearLever), GetValue(C.GearExtended)); return true;
            case GearDown: value = GearDownFrom(GetValue(C.GearLever), GetValue(C.GearExtended)); return true;
            case ApuGenOn:
                value = Both(GetValue(C.ApuRpm), GetValue(C.ApuGenOff),
                    (rpm, genOff) => rpm >= C.ApuRunningRpm && genOff < 0.5);
                return true;
            case BothRunOn:
                value = Both(GetValue(C.LEngRun), GetValue(C.REngRun), (l, r) => l > 0.5 && r > 0.5);
                return true;
            case TakeoffFlapsSet:
            {
                double f = GetValue(C.FlapLever);
                value = double.IsNaN(f) ? double.NaN : IsTakeoffFlapDetent(f) ? 1.0 : 0.0;
                return true;
            }
            case BatteriesRead:
                value = double.IsNaN(GetValue(C.Battery1)) || double.IsNaN(GetValue(C.Battery2)) ? 0.0 : 1.0;
                return true;
            case ApuShutDown:
                value = Both(GetValue(C.ApuRpm), GetValue(C.ApuDoor), (rpm, door) => rpm < 1 && door < 0.02);
                return true;
        }
        if (TestValues != null && TestValues.TryGetValue(field, out value)) return true;
        value = double.NaN;
        return false;
    }

    /// <summary>Tests only: a fixed cache read before the SimConnect one (null in the app).</summary>
    internal Dictionary<string, double>? TestValues { get; init; }

    // ---- Small read helpers the flows and lines share ----

    /// <summary>True only when the field is READ at the position (unread is false).</summary>
    public bool At(string field, int position) => IsPosition(field, position);

    /// <summary>A three-position anti-ice knob in AUTO or ON (the Before Taxi card's "AUTO or ON").</summary>
    public bool AutoOrOn(string field)
    {
        double v = GetValue(field);
        return !double.IsNaN(v) && v > 0.5;
    }

    public bool OnTheGround => IsOn(C.OnGround);

    /// <summary>A flap lever detent the A220 takes off with, 2 to 4 (0, 1, FULL and NaN are not).</summary>
    internal static bool IsTakeoffFlapDetent(double lever) => lever is >= 1.5 and <= 4.5;

    /// <summary>"flaps 2" for the read-back live value, null when unread.</summary>
    public string? FlapsText()
    {
        double f = GetValue(C.FlapLever);
        if (double.IsNaN(f)) return null;
        int d = (int)Math.Round(f);
        return d >= 5 ? "flaps full" : $"flaps {d}";
    }
}
