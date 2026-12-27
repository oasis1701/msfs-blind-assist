namespace MSFSBlindAssist.FirstOfficer.C680;

using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using E = C680FoStateEvaluator;

/// <summary>
/// The Citation Sovereign+ procedures: one phase per checklist of the aircraft's short normal card, in its order
/// and under its titles. The read-backs read after them are BA's own state checklists (<see cref="C680FoReadbacks"/>).
/// The steps of a phase are the aircraft's full normal checklists for it, spelled out one control at a time, and
/// nothing is hidden inside a step: an engine start, the APU start and the standby power test are their own
/// writes and waits. A test the First Officer runs is one row too, saying passed or failed ([FOC-9]).
///
/// The First Officer is there to take work off the pilot in the busy phases, not to copy a two-crew workflow.
/// It sets the switches, levers it can set to a fixed value (the speedbrakes, the trims after landing) and waits
/// on what it can read; a check it can only read speaks up when it does not hold. The Captain's own steps are
/// spoken and never written, grouped at the top or bottom of a flow: the throttles, the flap settings and the
/// brake handle, the FMS, V speeds and landing elevation (FO-2), external power, the checks done with hands and
/// eyes, and everything the list leaves "as required" or "as desired" ([FOC-4]). The touchscreen items it does own
/// (NAV lights, transponder, radar) it sets without the touchscreen, so the pilot's page never moves
/// (<see cref="SkywardC680Definition.FirstOfficerWriteKeys"/>). A guard comes first even so (FO-25), and a gear line's read-only wait
/// stays last (FO-13).
///
/// A flow runs in any normal condition: a step already done is "Already set", and a source the pilot chose
/// (external power or the APU) is left as it is. It refuses only a real ordering fault, read-only, before it
/// writes anything (FO-25): no start without the batteries, nothing that cuts engines or power in the air, no
/// power-down over a running engine.
/// </summary>
internal static class C680FoProcedures
{
    public const string Preparation = "PREPARATION", ApuStart = "APU_START", BeforeEngineStart = "BEFORE_ENGINE_START",
        AfterStart = "AFTER_START", Taxi = "TAXI", LineUp = "LINE_UP", BeforeTakeoff = "BEFORE_TAKEOFF",
        AfterTakeoff = "AFTER_TAKEOFF", Climb = "CLIMB", Descent = "DESCENT", Approach = "APPROACH",
        BeforeLanding = "BEFORE_LANDING", AfterLanding = "AFTER_LANDING", Parking = "PARKING", Shutdown = "SHUTDOWN";

    // The definition's own rows, read once for the numbers of their positions (their ValueDescriptions). Declared
    // before the positions: static fields initialise in this order.
    private static readonly Lazy<Dictionary<string, SimVarDefinition>> Rows = new(() => new SkywardC680Definition().GetVariables());

    /// <summary>The value the definition's row <paramref name="key"/> names <paramref name="words"/>; throws when the
    /// row does not name it, so a renamed position fails the build's tests, never a flight.</summary>
    internal static int Position(string key, string words)
    {
        if (Rows.Value.TryGetValue(key, out var row))
            foreach (var (value, name) in row.ValueDescriptions)
                if (string.Equals(name, words, StringComparison.Ordinal)) return (int)Math.Round(value);
        throw new ArgumentException($"{key} names no position {words}");
    }

    /// <summary>Selector positions, by the words the definition's rows give them (the read-backs and the evaluator
    /// read these same numbers).</summary>
    internal static readonly int EmerLtsArm = Position("C680_EMER_LTS", "Arm"), EmerLtsOff = Position("C680_EMER_LTS", "Off"),
        StandbyOn = Position("C680_STBY_PWR", "On"), StandbyOff = Position("C680_STBY_PWR", "Off"),
        StandbyTest = Position("C680_STBY_PWR", "Test"), GenOn = Position("C680_GEN_L", "On"),
        KnobOff = Position("C680_APU_KNOB", "Off"), KnobOn = Position("C680_APU_KNOB", "On"), KnobStart = Position("C680_APU_KNOB", "Start"),
        CrossfeedOff = Position("C680_CROSSFEED", "Off"), BleedNorm = Position("C680_BLEED_L", "NORM"),
        PressSourceNorm = Position("C680_PRESS_SRC", "NORM"),
        GearUp = Position("C680_GEAR", "Up"), GearDown = Position("C680_GEAR", "Down"),
        FlapsUp = Position("C680_FLAPS", "Up"), FlapsFull = Position("C680_FLAPS", "Full"),
        XpdrStandby = Position("C680_XPDR_STATE", "Standby"), XpdrAltitude = Position("C680_XPDR_STATE", "Alt");

    /// <summary>The First Officer's avionics settings, as <see cref="C680AvionicsSettings"/> numbers them.</summary>
    internal static readonly int TrafficAuto = C680AvionicsSettings.TrafficAutoIndex,
        RadarOff = C680AvionicsSettings.RadarIndex("Off"),
        RadarStandby = C680AvionicsSettings.RadarIndex("Standby"),
        RadarWeather = C680AvionicsSettings.RadarIndex("Weather");

    /// <summary>"ENGINE RUN/STOP Button (N2 ≥ 9%): RUN", the aircraft's Starting Engines list.</summary>
    public const double RunAtN2 = 9;
    /// <summary>How long the starter may take to reach <see cref="RunAtN2"/> before the start is given up.</summary>
    public const int StarterSpinUpSeconds = 40;
    /// <summary>"Abort start if stabilized idle is not achieved within 90 seconds of engine light up", with a
    /// margin for the light-up itself (15 seconds in the same list).</summary>
    public const int IdleSeconds = 105;
    /// <summary>How long the APU may take to reach its running RPM.</summary>
    public const int ApuStartSeconds = 90;
    /// <summary>The definition holds STBY PWR in Test for three seconds and lets it spring to Off; this waits past it.</summary>
    public const int StandbyTestSeconds = 6;
    /// <summary>How long both engine generators may take to come on line after their switches (13 s measured on 2020).</summary>
    public const int GeneratorsOnLineSeconds = 30;
    /// <summary>Shutdown waits this long after the lights before the batteries go off.</summary>
    public const int BatteriesOffDelaySeconds = 30;

    /// <summary>The stabilizer set after landing, ready for the next departure: the takeoff band's middle, in the
    /// whole degrees the pitch trim set takes.</summary>
    public static readonly int StabTakeoffDegrees =
        (int)Math.Round((C680Trim.StabilizerBandMinDeg + C680Trim.StabilizerBandMaxDeg) / 2, MidpointRounding.AwayFromZero);

    private static bool On(double v) => v > 0.5;
    private static Func<double, bool> Is(int n) => v => Math.Abs(v - n) < 0.5;
    private static bool ExtPowerOn(C680FoStateEvaluator s) => s.IsPosition(E.ExternalPowerOffField, 0);

    /// <summary>
    /// Every phase in flying order. <paramref name="manageYawDamper"/> is the "Manage yaw damper" setting, read
    /// when a step runs: off, the yaw damper steps are left to the Captain.
    /// </summary>
    public static List<C680FoPhase> Build(Func<bool> manageYawDamper) => new()
    {
        BuildPreparation(), BuildApuStart(), BuildBeforeEngineStart(), BuildAfterStart(),
        BuildTaxi(manageYawDamper), BuildLineUp(manageYawDamper), BuildBeforeTakeoff(manageYawDamper),
        BuildAfterTakeoff(), BuildClimb(), BuildDescent(), BuildApproach(), BuildBeforeLanding(),
        BuildAfterLanding(manageYawDamper), BuildParking(), BuildShutdown(),
    };

    // The yaw damper off for a ground roll: the rudder steers the nosewheel only with it off. Left alone when the
    // setting is off, and while the autopilot is engaged (switching the yaw damper off would take it with it).
    private static C680FoPhase YawDamperOff(this C680FoPhase p, string id, Func<bool> manage)
        => p.Set(id, "Yaw damper: off", "C680_AP_YD", 0, E.YawDamperOffField, On)
            .LeaveAlone(s => !manage() || !s.IsOn(E.AutopilotOffField),
                "Yaw damper left to you.");

    // A guard: read-only, and the flow stops when it does not hold (FO-25).
    private static C680FoPhase Guard(this C680FoPhase p, string id, string label, string field, int seconds = 3)
        => p.Check(id, label, field, On, seconds).StopOnFailure();

    // One engine's start as the aircraft's Starting Engines list has it, one row per action and wait. A start
    // that does not get there stops the flow, and the executor puts it back ([FOC-6]).
    private static C680FoPhase EngineStart(this C680FoPhase p, string prefix, bool left)
    {
        string side = left ? "Left" : "Right";
        string running = left ? E.LeftRunningField : E.RightRunningField;
        return p
            .Run(prefix + "_STARTER", $"{side} engine: starter", left ? "C680_STARTER_L" : "C680_STARTER_R", 1, running, On).StopOnFailure()
            .Check(prefix + "_N2", FormattableString.Invariant($"{side} engine N2 at {RunAtN2:0} percent"),
                left ? E.LeftN2Field : E.RightN2Field, v => v >= RunAtN2, StarterSpinUpSeconds).StopOnFailure()
            .RunOnlyIfSent(prefix + "_STARTER")
            .Set(prefix + "_RUN", $"{side} RUN/STOP button: run", left ? "C680_RUN_L" : "C680_RUN_R", 1,
                left ? E.LeftRunField : E.RightRunField, On).StopOnFailure()
            .Check(prefix + "_IDLE", $"{side} engine at idle", running, On, IdleSeconds).StopOnFailure();
    }

    private static C680FoPhase BuildPreparation()
    {
        const string P = Preparation;
        return new C680FoPhase(P, "Preparation", "Circuit breakers, standby power test, emergency lights, batteries, the gear check, the voice recorder test, hydraulic quantity and oxygen.")
            .Captain("PR_EFB", "EFB: synced and on.", null)
            .Captain("PR_PREFLIGHT", "Preflight inspection: done. In the sim, remove the covers on the EFB Home page.", null)
            .Captain("PR_THROTTLES", "Throttles: cutoff.",
                s => s.IsOn(E.ThrottlesIdleField) && s.IsOn(E.RunBothStopField))
            // Reads every breaker and names the pulled ones (FOC-9); pushing one in stays the Captain's.
            .Run("PR_BREAKERS", "Circuit breakers check", C680FoTests.Breakers, 1)
            .LeaveAlone(s => !s.HasBreakers, "On MSFS 2020 this aircraft has no circuit breakers.")
            // The test row holds the switch at Test and reads the green light (FOC-9).
            .Run("PR_STBY_TEST", "Standby power test", C680FoTests.StandbyPower, 1, "C680_STBY_PWR", Is(StandbyOn))
            .Check("PR_STBY_TESTED", "Standby power test done", "C680_STBY_PWR", Is(StandbyOff), StandbyTestSeconds)
            .RunOnlyIfSent("PR_STBY_TEST")
            .Set("PR_STBY", "Standby power: on", "C680_STBY_PWR", StandbyOn)
            .Set("PR_EMER_LTS", "Emergency lights: arm", "C680_EMER_LTS", EmerLtsArm)
            .Multi("PR_BATT", "Both batteries: on", new[] { ("C680_BATT_L", 1), ("C680_BATT_R", 1) }, E.BattsOnField, On)
            .Check("PR_BATT_VOLTS", FormattableString.Invariant($"Battery voltage: {E.MinimumBatteryVolts:0} volts minimum"),E.BatteryVoltsField, On, 10)
            .Multi("PR_ELEC", "Both ELEC buttons: norm", new[] { ("C680_ELEC_L", 1), ("C680_ELEC_R", 1) }, E.ElecNormField, On)
            .Check("PR_GEAR", "Landing gear handle: down, three green", E.GearDownLockedField, On, 5)
            .Run("PR_CVR", "Voice recorder test", C680FoTests.VoiceRecorder, 1)
            .Run("PR_HYD", "Hydraulic quantity check", C680FoTests.Hydraulics, 1)
            .Run("PR_OXY", "Oxygen pressure check", C680FoTests.Oxygen, 1)
            .Captain("PR_FLAPS", "Flap handle: agrees with the flap position.", null)
            // The trims are set in APU Start, after the load they depend on (AP_TRIMS).
            .Captain("PR_POWER", "Power source: as desired. External power, or run APU Start. Warning: never use external power on MSFS 2020. It breaks the whole electrical system.",
                s => s.IsOn(E.PowerSourceField));
    }

    private static C680FoPhase BuildApuStart()
    {
        const string P = ApuStart;
        const string ExtPower = "External power is on line: APU left alone.";
        return new C680FoPhase(P, "APU Start", "The APU started with its fire test, its generator and bleed on line, avionics and interior power, the touchscreen system tests, the cabin signs.")
            .Guard("AP_BATT", "Batteries on", E.BattsOnField)
            .Set("AP_NAV", "NAV lights: on", "C680_FO_NAV_LIGHTS", 1, "C680_NAV_LT", On)
            .Set("AP_INTERIOR_OFF", "Interior button: off for the battery start", "C680_INTERIOR", 0)
            .LeaveAlone(s => !s.IsPosition(E.PowerSourceField, 0), "A power source is on line: interior left on.")
            // The knob to On is the APU fire-detect self-test: the row turns it and reads the fire light's flash (FOC-9).
            .Run("AP_APU_ON", "APU: on, fire test", C680FoTests.ApuFire, 1, "C680_APU_KNOB", v => v > 0.5)
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Run("AP_APU_START", "APU: start", "C680_APU_KNOB", KnobStart, E.ApuRunningField, On)
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Check("AP_APU_RUNNING", "APU running", E.ApuRunningField, On, ApuStartSeconds).StopOnFailure()
            .RunOnlyIfSent("AP_APU_START")
            .Set("AP_GEN", "APU generator: on", "C680_APU_GEN", GenOn, E.ApuGenOnLineField, On)
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Check("AP_GEN_LINE", "APU generator on line", E.ApuGenOnLineField, On, 20)
            .RunOnlyIfSent("AP_GEN")
            .Set("AP_BLEED", "APU bleed: on", "C680_APU_BLEED", 1)
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Multi("AP_AVN", "Both avionics buttons: on", new[] { ("C680_AVN_L", 1), ("C680_AVN_R", 1) }, E.AvionicsOnField, On)
            // The MFD touchscreen's System Tests, on the First Officer's own side's touchscreen, once the avionics have power.
            .Run("AP_SYSTEM_TESTS", "Touchscreen system tests", C680FoTests.Touchscreen, 1)
            .Set("AP_INTERIOR", "Interior button: norm", "C680_INTERIOR", 1)
            .Multi("AP_SIGNS", "Cabin signs: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On)
            .Captain("AP_INT_LIGHTS", "Interior lights: as required.", null)
            .Captain("AP_GALLEY", "Galley preparation: as required.", null)
            .Captain("AP_LOAD", "Payload and fuel: loaded on the EFB.")
            // The card's Preparation lines, set here: the takeoff trim depends on the load just entered.
            .Captain("AP_TRIMS", "Stabilizer, aileron and rudder trim: check, set for takeoff.", null)
            .Captain("AP_FMS", "FMS: initialized and programmed.", null)
            .Captain("AP_DEPARTURE", "Departure settings: checked. Takeoff data and V speeds on the MFD touchscreen.", null);
    }

    private static C680FoPhase BuildBeforeEngineStart()
    {
        const string P = BeforeEngineStart;
        return new C680FoPhase(P, "Engine Start","Your checks and clearance, then lights and signs, APU air off, and both engines started, left first.")
            .Guard("BS_BATT", "Batteries on", E.BattsOnField)
            // The brake set or released (a pushback start has it released): the Captain's, and nothing waits on it.
            .Captain("BS_PARK", "Parking brake: as required.", null)
            .Captain("BS_DOOR", "Cabin door: closed, on the EFB.", null)
            .Captain("BS_PAX", "Passenger briefing, seats and seat belts, cockpit windows: done.", null)
            .Captain("BS_EICAS", "EICAS, fuel quantity and balance: check.", null)
            .Captain("BS_ATIS", "ATIS and FMS: as required.", null)
            // Where the Boeings' "Set MCP" line is, right before ACARS. With no schedule chosen the FMS speed target is 80 knots
            // (the MSFS 2024 default, 2026-12-26); once chosen, the avionics gave a target only after a flight reload (2026-12-27).
            .Captain("BS_GUIDANCE", "Speed, heading and initial altitude: set. For FMS speed: climb, cruise and descent schedules chosen on the MFD touchscreen's VNAV page, and the flight reloaded after the first time.", null)
            .Captain("BS_ACARS", "Start ACARS.")
            .Captain("BS_EXT_PWR", "External power: disconnected. Chocks: removed, on the EFB.", s => s.IsOn(E.ExternalPowerOffField))
            .Captain("BS_CLEARANCE", "Obtain pushback and start clearance.")
            .Set("BS_RECOG", "Ground recognition light: on", "C680_RECOG", 1)
            .Set("BS_NAV", "NAV lights: on", "C680_FO_NAV_LIGHTS", 1, "C680_NAV_LT", On)
            .Set("BS_PAX_SAFETY", "Passenger safety: on", "C680_PAX_SAFETY", 1)
            .Set("BS_MAX_COOL", "APU max cool: off", "C680_MAX_COOL", 0)
            .Set("BS_APU_BLEED", "APU bleed air: off", "C680_APU_BLEED", 0)
            .EngineStart("BS_L", left: true)
            .EngineStart("BS_R", left: false);
    }

    private static C680FoPhase BuildAfterStart()
    {
        const string P = AfterStart;
        return new C680FoPhase(P, "After Start", "Generators, the bus tie read, interior power, gust lock, bleed air and crossfeed, the autopilot test, then your checks.")
            .Guard("AS_RUNNING", "Both engines running", E.EnginesRunningField)
            .Multi("AS_GEN", "Both generators: on", new[] { ("C680_GEN_L", GenOn), ("C680_GEN_R", GenOn) }, E.GensOnLineField, On)
            // Measured on 2020 (2026-12-09): the right generator came on line 13 s after its switch, so 30 s. The wait
            // is the generators line's too: a tick of it holds open this long for them (FO-11), as APU generator's does.
            .Check("AS_GENS_LINE", "Both generators on line", E.GensOnLineField, On, GeneratorsOnLineSeconds)
            .RunOnlyIfSent("AS_GEN")
            // Read only: on the ground the aircraft opens the bus tie itself once both generators are on line (1 s
            // later, measured the same day); its button answers only in the air. A tie still closed is spoken as a skip.
            .Check("AS_BUS_TIE", "Bus tie: open", E.BusTieOpenField, On, 30)
            .Set("AS_INTERIOR", "Interior button: on", "C680_INTERIOR", 1)
            .Set("AS_CONTROL_LOCK", "Gust lock: released", "C680_CONTROL_LOCK", 0)
            .Multi("AS_BLEED", "Bleed air knobs and pressure source: norm",
                new[] { ("C680_BLEED_L", BleedNorm), ("C680_BLEED_R", BleedNorm), ("C680_PRESS_SRC", PressSourceNorm) }, E.BleedNormField, On)
            .Set("AS_CROSSFEED", "Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            .Captain("AS_CONTROLS", "Flight controls: checked.", null)
            // Engaged, disconnected with the yoke button, the flight directors put back, and the AP FAIL advisory read (FOC-9).
            .Run("AS_AP_TEST", "Autopilot test", C680FoTests.Autopilot, 1)
            .Captain("AS_FLAPS", "Flaps: set for takeoff.", s => s.IsOn(E.TakeoffFlapsField))
            .Captain("AS_APU", "APU: as required.", null);
    }

    private static C680FoPhase BuildTaxi(Func<bool> manageYd)
    {
        const string P = Taxi;
        return new C680FoPhase(P, "Taxi", "Taxi light and the yaw damper, the configuration and taxi checks read, then your checks.")
            .Set("TX_TAXI_LIGHT", "Taxi light: on", "C680_TAXI", 1)
            .YawDamperOff("TX_YD", manageYd)
            // Read only, each spoken as a skip when it does not hold.
            .Check("TX_CONFIG", "Flaps and speedbrakes: set for takeoff", E.TakeoffConfigField, On, 3)
            .Check("TX_ANTISKID", "Antiskid: on", "C680_ANTISKID", On, 3)
            .Check("TX_RUDDER_BIAS", "Rudder bias: on", "C680_RB_POWERED", On, 3)
            .Check("TX_REVERSERS", "Thrust reversers: stowed", E.ReversersStowedField, On, 3)
            .Captain("TX_XPDR", "Transponder: as required.", null)
            .Captain("TX_ANTI_ICE", "Engine anti-ice: as required.", null)
            .Captain("TX_PARK", "Parking brake: release when ready to taxi.", s => s.IsPosition("C680_PARK_BRAKE", 0))
            .Captain("TX_BRAKES", "Brakes, nosewheel steering and flight instruments: checked as you start rolling.", null)
            .Captain("TX_TRIMS_SPEEDS", "Trims and speeds: checked.", null)
            .Captain("TX_CABIN", "Cabin: ready. Crew briefing: completed.", null);
    }

    private static C680FoPhase BuildLineUp(Func<bool> manageYd)
    {
        const string P = LineUp;
        return new C680FoPhase(P, "Line Up", "Anti-collision lights, the seat belt sign recycled, the yaw damper off, speedbrakes in, trim read.")
            .Set("LU_ANTI_COLL", "Anti-collision lights: on", "C680_ANTI_COLL", 1)
            .Sequence("LU_SEAT_BELTS", "Seat belt sign: recycle, on", new[] { ("C680_SEAT_BELTS", 0), ("C680_SEAT_BELTS", 1) })
            .Run("LU_RADAR", "Radar: WX", C680AvionicsSettings.RadarKey, RadarWeather, null, null)
            // The transponder at Altitude, then the traffic mode to the touchscreen's Auto, which is TA/RA (a
            // transponder mode other than Altitude would put the traffic mode back to Standby). TA/RA is a traffic
            // mode on the G5000, not a transponder mode, so the line names each as the touchscreen does.
            .Sequence("LU_XPDR", "Transponder: ALT, traffic: Auto (TA/RA)",new[] { ("C680_FO_XPDR_MODE", XpdrAltitude), (C680AvionicsSettings.TrafficModeKey, TrafficAuto) })
            .YawDamperOff("LU_YD", manageYd)
            // Set, as before and after landing (the owner, 2026-12-17): a lever with one fixed value is the First Officer's ([FOC-4]).
            .Set("LU_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On)
            .Check("LU_STAB_TRIM", "Stabilizer trim in the takeoff band", E.StabInBandField, On, 3)
            .Captain("LU_RWY_HDG", "Runway heading: checked.", null)
            // NAV pressed for the Captain, who may change it after (the owner, 2026-12-07 and 2026-12-17; as the Fenix First
            // Officer sets its heading to managed), only where it follows the FMS ([FOC-10]); else the line stays the Captain's.
            .Set("LU_FD", "Flight director: NAV", "C680_AP_NAV", 1)
            .LeaveAlone(s => !s.IsOn(E.FmsNavReadyField), "Captain action required: Flight director: HDG, NAV or LNAV.")
            .Captain("LU_CLEARANCE", "Obtain takeoff clearance.");
    }

    private static C680FoPhase BuildBeforeTakeoff(Func<bool> manageYd)
    {
        const string P = BeforeTakeoff;
        return new C680FoPhase(P, "Before Takeoff", "Cleared for takeoff: pitot heat, landing lights and the gust lock.")
            .Multi("BT_PITOT", "Pitot static: on", new[] { ("C680_PITOT_L", 1), ("C680_PITOT_R", 1) }, E.PitotOnField, On)
            .Run("BT_PITOT_CHECK", "Pitot heat check", C680FoTests.PitotHeat, 1)
            .Multi("BT_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On)
            .Set("BT_CONTROL_LOCK", "Gust lock: released", "C680_CONTROL_LOCK", 0)
            .YawDamperOff("BT_YD", manageYd)
            .Set("BT_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On)
            .Captain("BT_EICAS", "EICAS: checked.", null)
            .Captain("BT_TIMER", "Timer: start.", null);
    }

    private static C680FoPhase BuildAfterTakeoff()
    {
        const string P = AfterTakeoff;
        return new C680FoPhase(P, "After Takeoff", "Gear up, landing lights off, your items, then the gear confirmed up.")
            .Guard("AT_AIRBORNE", "Airborne", E.AirborneField)
            .Set("AT_GEAR", "Landing gear: up", "C680_GEAR", GearUp)
            .LeaveAlone(s => !s.IsOn(E.AirborneField), "On the ground: landing gear left down.")
            .Multi("AT_LDG_LIGHTS", "Landing lights: off", new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0) }, E.LandingLightsOffField, On)
            .Captain("AT_ANTI_ICE", "Anti-ice: as required.", null)
            .Captain("AT_FLAPS", "Flaps: up, at V2 plus 10 and above 400 feet.", s => s.IsPosition("C680_FLAPS", FlapsUp))
            .Captain("AT_POWER", "Climb power: MCT.", null)
            // The gear line's own read-only wait, last (FO-13).
            .Check("AT_GEAR_UP", "Landing gear up", E.GearUpField, On, 20);
    }

    private static C680FoPhase BuildClimb()
    {
        const string P = Climb;
        return new C680FoPhase(P, "Climb", "Passing 10,000 feet: recognition and taxi lights off, the APU off before flight level 300.")
            .Multi("CL_LIGHTS", "Recognition and taxi lights: off", new[] { ("C680_RECOG", 0), ("C680_TAXI", 0) }, E.RecogTaxiOffField, On)
            .Set("CL_APU", "APU: off", "C680_APU_KNOB", KnobOff)
            .Captain("CL_ALTIMETERS", "Altimeters: set standard, cross-checked.", null)
            .Captain("CL_PRESS", "Pressurization: checked.", null)
            .Captain("CL_SIGNS", "Cabin signs: as required.", null);
    }

    private static C680FoPhase BuildDescent()
    {
        const string P = Descent;
        return new C680FoPhase(P, "Descent", "Cabin signs and the recognition and taxi lights on, then your descent preparation.")
            .Multi("DS_SIGNS", "Cabin signs: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On)
            .Multi("DS_LIGHTS", "Recognition and taxi lights: on", new[] { ("C680_RECOG", 1), ("C680_TAXI", 1) }, E.RecogTaxiOnField, On)
            .Captain("DS_PRESS", "Pressurization: landing elevation set, on the MFD touchscreen.", null)
            .Captain("DS_ANTI_ICE", "Anti-ice: as required.", null)
            .Captain("DS_SPEEDS", "Speed bugs and nav aids: set. VREF and VAPP are in the table on the EFB's Descent checklist.", null)
            .Captain("DS_BRIEFING", "Approach briefing: completed. EFB: stowed.", null)
            .Captain("DS_APU", "APU: start as desired, below flight level 200 and 250 knots.");
    }

    private static C680FoPhase BuildApproach()
    {
        const string P = Approach;
        return new C680FoPhase(P, "Approach", "Crossfeed off, then your approach checks.")
            .Set("AR_CROSSFEED", "Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            // The long Approach list's "Minimums: Set" (the short card has no line for it, so no link). Off, the aircraft
            // has no minimums to call: the 2026-12-10 flight had them Off and heard no height call-outs. Done when the
            // PFD minimums read baro or radio.
            .Captain("AR_MINIMUMS", "Minimums: set, baro DA or MDA for the approach, on the PFD touchscreen's Minimums page.",
                s => s.IsOn(E.MinimumsSetField))
            .Captain("AR_ALTIMETERS", "Altimeters: set, cross-checked.", null)
            .Captain("AR_PRESS", "Cabin pressure: checked.", null)
            .Captain("AR_CABIN", "Cabin: ready.", null);
    }

    private static C680FoPhase BuildBeforeLanding()
    {
        const string P = BeforeLanding;
        return new C680FoPhase(P, "Before Landing", "Gear down, speedbrakes in, landing lights on, your items, then the gear confirmed down and locked.")
            .Set("BL_GEAR", "Landing gear: down", "C680_GEAR", GearDown)
            .Set("BL_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On)
            // The card has them on when cleared to land; set here, so landing needs no second flow.
            .Multi("BL_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On)
            .Captain("BL_FLAPS", "Flaps: land.", s => s.IsPosition("C680_FLAPS", FlapsFull))
            .Captain("BL_GA_ALT", "Go-around altitude: set.", null)
            .Captain("BL_EICAS", "EICAS: checked.", null)
            .Captain("BL_ANTI_ICE", "Anti-ice: as required.", null)
            // The gear line's own read-only wait, last (FO-13).
            .Check("BL_GEAR_DOWN", "Landing gear down, three green", E.GearDownLockedField, On, 20);
    }

    private static C680FoPhase BuildAfterLanding(Func<bool> manageYd)
    {
        const string P = AfterLanding;
        return new C680FoPhase(P, "After Landing", "Speedbrakes, flaps and trims cleaned up, the yaw damper off for taxi, anti-ice, pitot heat and lights off.")
            .Guard("AL_GROUND", "On the ground", E.OnGroundField)
            .Set("AL_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On)
            .Set("AL_FLAPS", "Flaps: up", "C680_FLAPS", FlapsUp)
            .Multi("AL_AIL_RUD_TRIM", "Aileron and rudder trim: zero", new[] { ("C680_TRIM_AIL_SET", 0), ("C680_TRIM_RUD_SET", 0) }, E.TrimsZeroField, On)
            .Set("AL_STAB_TRIM", "Stabilizer trim: takeoff band", E.PitchTrimSetKey, StabTakeoffDegrees, E.StabInBandField, On)
            .YawDamperOff("AL_YD", manageYd)
            .Multi("AL_WING_AI", "Wing anti-ice: off", new[] { ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0) }, E.WingAntiIceOffField, On)
            .Multi("AL_PITOT", "Pitot static: off", new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0) }, E.PitotOffField, On)
            .Multi("AL_LIGHTS", "Landing and recognition lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_RECOG", 0) }, E.LandingRecogOffField, On)
            .Set("AL_ANTI_COLL", "Anti-collision lights: off", "C680_ANTI_COLL", 0)
            .Run("AL_RADAR", "Radar: standby", C680AvionicsSettings.RadarKey, RadarStandby, null, null)
            .Captain("AL_XPDR", "Transponder: as required.", null)
            .Captain("AL_APU", "APU: as required.", null);
    }

    private static C680FoPhase BuildParking()
    {
        const string P = Parking;
        return new C680FoPhase(P, "Parking", "Brake holding, taxi light and anti-ice off, both engines stopped after two minutes at idle, lights and signs off.")
            .Guard("PK_GROUND", "On the ground", E.OnGroundField)
            .Captain("PK_THROTTLES", "Throttles: idle. Parking brake: set.", s => s.IsOn(E.ThrottlesIdleField) && s.IsOn("C680_PARK_BRAKE"))
            .Check("PK_PARK_HOLDING", "Parking brake holding", "C680_PARK_BRAKE_STATE", On, 5).StopOnFailure()
            .Set("PK_TAXI_LIGHT", "Taxi light: off", "C680_TAXI", 0)
            .Multi("PK_ANTI_ICE", "All anti-ice: off",
                new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0), ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0), ("C680_AI_ENG_L", 0), ("C680_AI_ENG_R", 0) },
                E.AntiIceOffField, On)
            // "Operate at idle for two minutes prior to shutdown": counted from when both engines reached idle.
            .Check("PK_COOLED", "Engines two minutes at idle", E.IdleCooledField, On, C680IdleTimer.CoolSeconds + 10).StopOnFailure()
            .Multi("PK_RUN_STOP", "Power levers: cutoff, both RUN/STOP buttons", new[] { ("C680_RUN_L", 0), ("C680_RUN_R", 0) }, E.RunBothStopField, On)
            .LeaveAlone(s => !s.IsOn(E.OnGroundField), "Not on the ground: engines left running.")
            .Set("PK_RECOG", "Ground recognition light: off", "C680_RECOG", 0)
            .Multi("PK_SIGNS", "Cabin signs: off", new[] { ("C680_SEAT_BELTS", 0), ("C680_PAX_SAFETY", 0) }, E.SignsOffField, On)
            .Sequence("PK_XPDR", "Transponder: 0000, standby", new[] { ("C680_XPDR_SET", 0), ("C680_FO_XPDR_MODE", XpdrStandby) })
            .Captain("PK_CHOCKS", "Chocks: in place on the EFB, then release the parking brake.", null);
    }

    private static C680FoPhase BuildShutdown()
    {
        const string P = Shutdown;
        return new C680FoPhase(P, "Shutdown", FormattableString.Invariant($"Avionics, interior and standby power, the APU and the lights off, then the batteries {BatteriesOffDelaySeconds} seconds later."))
            .Guard("SD_GROUND", "On the ground", E.OnGroundField)
            .Guard("SD_STOPPED", "Engines stopped", E.EnginesStoppedField, 120)
            .Multi("SD_AVN", "Avionics buttons: off", new[] { ("C680_AVN_L", 0), ("C680_AVN_R", 0) }, E.AvionicsOffField, On)
            .Set("SD_INTERIOR", "Interior button: off", "C680_INTERIOR", 0)
            .Set("SD_EMER_LTS", "Emergency lights: off", "C680_EMER_LTS", EmerLtsOff)
            .Set("SD_STBY", "Standby power: off", "C680_STBY_PWR", StandbyOff)
            .Run("SD_RADAR", "Radar: off", C680AvionicsSettings.RadarKey, RadarOff, null, null)
            .Set("SD_APU", "APU: off", "C680_APU_KNOB", KnobOff)
            .Set("SD_NAV", "NAV lights: off", "C680_FO_NAV_LIGHTS", 0, "C680_NAV_LT", v => v < 0.5)
            .Multi("SD_LIGHTS", "Exterior lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_TAXI", 0), ("C680_RECOG", 0), ("C680_PULSE", 0), ("C680_ANTI_COLL", 0), ("C680_WING_LT", 0), ("C680_TAIL_FLOOD", 0) },
                E.ExteriorLightsOffField, On)
            .Wait("SD_WAIT", "Before the batteries go off", BatteriesOffDelaySeconds)
            .Multi("SD_BATT", "Batteries 1 and 2: off", new[] { ("C680_BATT_L", 0), ("C680_BATT_R", 0) }, E.BattsOffField, On)
            .LeaveAlone(s => !s.IsOn(E.ParkedField), "Not parked with the engines stopped: batteries left on.");
    }
}
