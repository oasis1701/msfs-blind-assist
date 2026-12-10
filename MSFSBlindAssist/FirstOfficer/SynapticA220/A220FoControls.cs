using MSFSBlindAssist.Aircraft.A220;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// The Synaptic A220-300 controls the First Officer writes and reads, by the KEY
/// <see cref="MSFSBlindAssist.Aircraft.SynapticA220Definition"/> registers, with the position
/// values each one takes. Every write goes through the definition's own
/// <c>HandleUIVariableSet</c> (the panels' path), so the FO and the panels can never disagree.
///
/// Where each value comes from (all confirmed against the package's own files, see the test
/// plan's verification table):
///  - the three-position overhead knobs (PTU, ACMP 3A/3B/2B, cowl and wing anti-ice) are
///    <c>A220_KnobLarge3State</c> templates whose VAR is the L:var itself (Overhead/Hydraulics.xml,
///    Overhead/AntiIce.xml), 0 Off / 1 Auto / 2 On (simvars.mdx);
///  - the eyebrow switches are <c>A220_Switch</c> templates, VAR_WRITE = <c>(&gt;L:…)</c>
///    (Overhead/Lights.xml): seat belts / no PED 0 Off / 1 Auto / 2 On, taxi 0 Off / 1 Narrow /
///    2 Wide, emergency lights 0 Off / 1 Arm / 2 On (KnobLarge3StateNarrow), the rest 0/1;
///  - the latched korries (APU GEN, APU BLEED, NOSE STEER, DOME) are <c>A220_ButtonPBA</c>
///    IS_LATCHED, whose VAR is the latch: the "Off" ones read 1 = selected OFF;
///  - the engine run switches write <c>K:ENGINE_MASTER_n_SET</c> and read
///    <c>L:A22X Engine n Master</c> (Pedestal/Throttles.xml), the start mode knob is an L:var
///    0 L Eng Crank / 1 Auto / 2 R Eng Crank;
///  - the parking brake writes <c>K:PARKING_BRAKE_SET</c> and reads <c>L:A22X Parking Brake</c>
///    (Pedestal/FlightControls.xml);
///  - the batteries are the stock <c>ELECTRICAL MASTER BATTERY:n</c> (Overhead/Electrical.xml,
///    A220_KnobBattery) — the definition TOGGLES them, so the executor refuses an unread one;
///  - external power is a momentary toggle <c>L:A22X External Power Toggle</c> read back on
///    <c>L:A22X External Power In Use</c> (Overhead/Electrical.xml) — also refused unread;
///  - the APU switch 0 Off / 1 Run / 2 Start, START held ~3.3 s by the definition (Overhead/APU.xml
///    reads 2 as 1 after 3 s: a hold-to-start);
///  - the flap lever is the stock handle index 0-5 (Pedestal/FlightControls.xml FCTL_FLAPS_LEVER).
/// </summary>
public static class A220FoControls
{
    // ---- Electrical / APU ----
    public const string Battery1 = "A22X_BATTERY_1";
    public const string Battery2 = "A22X_BATTERY_2";
    public const string ExtPower = "A22X_EXT_PWR";               // 1 = in use
    public const string ExtPowerAvailable = "A22X_EXT_PWR_AVAILABLE";
    public const string GpuAttached = "A22X_GPU_AVAIL";
    public const string ApuSwitch = "A22X_APU_SWITCH";           // 0 Off / 1 Run / 2 Start
    public const string ApuRpm = "A22X_APU_RPM";                 // percent
    public const string ApuDoor = "A22X_APU_DOOR";               // 0 closed .. 1 open
    public const string ApuGenOff = "A22X_APU_GEN_OFF";          // 1 = selected OFF
    public const string ApuBleedOff = "A22X_APU_BLEED_OFF";      // 1 = selected OFF

    // ---- Hydraulics ----
    public const string Ptu = "A22X_PTU";
    public const string Acmp3A = "A22X_ACMP_3A";
    public const string Acmp3B = "A22X_ACMP_3B";
    public const string Acmp2B = "A22X_ACMP_2B";

    // ---- Anti-ice ----
    public const string LCowl = "A22X_L_COWL_AI";
    public const string RCowl = "A22X_R_COWL_AI";
    public const string Wing = "A22X_WING_AI";

    // ---- Engines (L = engine 1, R = engine 2) ----
    public const string StartMode = "A22X_ENG_START_MODE";       // 1 = Auto
    public const string LEngRun = "A22X_ENG_MASTER_1";
    public const string REngRun = "A22X_ENG_MASTER_2";
    public const string LStarter = "A22X_ENG1_STARTER";
    public const string RStarter = "A22X_ENG2_STARTER";

    // ---- Lights and signs ----
    public const string NavLights = "A22X_NAV_LIGHTS";
    public const string Beacon = "A22X_BEACON_LIGHTS";
    public const string Strobe = "A22X_STROBE_LIGHTS";
    public const string TaxiLights = "A22X_TAXI_LIGHTS";         // 0 Off / 1 Narrow / 2 Wide
    public const string LLanding = "A22X_L_LANDING_LIGHTS";
    public const string RLanding = "A22X_R_LANDING_LIGHTS";
    public const string NoseLanding = "A22X_NOSE_LANDING_LIGHTS";
    public const string SeatBelts = "A22X_SEAT_BELT_LIGHTS";     // 0 Off / 1 Auto / 2 On
    public const string NoPed = "A22X_NO_PED_LIGHTS";            // 0 Off / 1 Auto / 2 On
    public const string EmerLights = "A22X_EMERGENCY_LIGHTS";    // 0 Off / 1 Arm / 2 On
    public const string Dome = "A22X_DOME_LIGHTS";

    // ---- Gear, brakes, flaps ----
    public const string ParkBrake = "A22X_PARKING_BRAKE";
    public const string NoseSteerOff = "A22X_NOSE_STEER_OFF";    // 1 = steering selected OFF
    public const string GearLever = "A22X_GEAR_LEVER";           // GEAR HANDLE POSITION, 0..1 (read only)
    public const string GearExtended = "A22X_GEAR_EXT";          // GEAR TOTAL PCT EXTENDED, 0..1 (read only)
    public const string FlapLever = "A22X_FLAP_LEVER";           // FLAPS HANDLE INDEX 0..5
    public const string OnGround = "SIM_ON_GROUND";

    // ---- Position values ----
    public const int Off = 0, Auto = 1, On = 2;            // three-position knobs and signs
    public const int TaxiWide = 2;
    public const int EmerArm = 1;
    public const int StartModeAuto = 1;
    public const int ApuOff = 0, ApuRun = 1, ApuStart = 2;

    /// <summary>The keys the definition TOGGLES rather than sets (its HandleUIVariableSet fires the
    /// toggle when its own cached value differs, and an UNKNOWN cache counts as different). The
    /// executor refuses each while its state is unread, so a toggle is never fired blind.</summary>
    public static readonly IReadOnlySet<string> ToggleKeys =
        new HashSet<string>(StringComparer.Ordinal) { Battery1, Battery2, ExtPower };

    /// <summary>The APU RPM (percent) at and above which the APU counts as running — the same
    /// 95 % "available" line the FlyByWire APUs use; the vendor's taxi.FLT shows 100 % at rest.</summary>
    public const double ApuRunningRpm = 95;

    /// <summary>Engine N2 (stock TURB ENG N2, percent) at and above which a started engine counts as
    /// at idle. The vendor's own taxi.FLT preset holds both engines at 63 % N2 at ground idle.</summary>
    public const double EngineIdleN2 = 55;

    /// <summary>Below this N2 an engine counts as stopped (the fleet's 10 % line).</summary>
    public const double EngineStoppedN2 = 10;

    /// <summary>
    /// The control an ECL sensed state names, from <see cref="A220EclActionMap"/> — the mapping the
    /// existing live-ECL "do this item" already uses, so a read-back line here and the live ECL
    /// test the same switch at the same value. Throws for an unmapped name: a read-back line may
    /// only auto-detect on a mapped, verified control.
    /// </summary>
    public static (string Key, int Value) Sensed(string eclVariable)
    {
        if (!A220EclActionMap.TryGet(eclVariable, out var a) || !a.IsMapped)
            throw new ArgumentException($"ECL state {eclVariable} has no mapped control", nameof(eclVariable));
        return (a.ControlKey!, (int)a.Value);
    }
}
