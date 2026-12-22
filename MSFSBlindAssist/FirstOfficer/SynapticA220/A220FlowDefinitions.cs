using MSFSBlindAssist.FirstOfficer.Models;
using C = MSFSBlindAssist.FirstOfficer.SynapticA220.A220FoControls;
using S = MSFSBlindAssist.FirstOfficer.SynapticA220.A220StateEvaluator;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

using Flow = Models.FlowDefinition<A220StateEvaluator>;
using Step = Models.FlowStep<A220StateEvaluator>;

/// <summary>
/// Synaptic A220-300 First Officer flows. The A220 is the Bombardier CS300 — Pro Line Fusion,
/// EICAS (not ECAM), its own normal checklist — so these are NOT the A320 card's flows.
///
/// Sources, in this order of authority:
///  1. The aircraft's OWN electronic normal checklist, the stock pack
///     <c>Official\OneStore\inibuilds-aircraft-a220\Config\Default\checklists.json</c>
///     (ECL_BCS3_SYN_072826_KG, = Checklists/A220_Checklist.txt): which phases exist (Power-on,
///     Preflight, Before start, Before taxi, Before takeoff, After takeoff, High altitude climb,
///     Descent and approach, Before landing, After landing, After go-around, Shutdown, Power-off)
///     and every switch position each list checks.
///  2. The Synaptic A220 Solo Pilot Guide (repo root, written from the Synaptic manual v1.0.0):
///     the flow ORDER and the items the checklist leaves "as required" — §6 power-up, §9 before
///     start and APU, §10 engine start (RIGHT engine first, wait for a stable start, never cycle
///     a run switch), §10.3 after-start flow, §11 before takeoff, §12 takeoff, §14/16 descent and
///     approach, §19 after landing / shutdown / power-off.
///  3. The vendor's own flight presets (SimObjects\…\apron.FLT, taxi.FLT, runway.FLT …), which
///     record the switch positions Synaptic considers normal in each phase (hydraulic pumps OFF at
///     the apron and AUTO from taxi on, taxi lights WIDE when taxiing, landing lights and seat
///     belts ON at the runway, emergency lights ARM once occupied, nose steering OFF when parked).
///  No public A220 FCOM normal procedure was found to cross-check (searched 2026-10-19).
///
/// Where the sources DISAGREE (flagged here and in the test plan):
///  - Hydraulic pumps at power-up: the ECL Power-on list checks HYD 3A/3B/2B AUTO; the solo guide
///    (§6.3) and the vendor apron preset have them OFF until after start. The FO follows the
///    aircraft's checklist (AUTO at Power-on), so its read-back lines tick; After Start still
///    confirms AUTO (solo §10.3).
///  - Power-on's "R ENG RUN — OFF" is sensed on L_ENG_RUN_ON in the shipped pack (a vendor
///    slip); the FO reads the right run switch for that line.
///  - The shipped Power-off list does not turn the hydraulic pumps off until Power-off, where the
///    solo guide turns them off at Shutdown (§19.2). The FO follows the checklist (Power-off).
///  - "ANTI-ICE, WING (below FL350) — AUTO" on Descent and approach: the FO selects AUTO but
///    leaves a knob the pilot set ON alone (icing), and the line accepts AUTO or ON.
///
/// Rules every flow keeps: nothing toggles blind (the batteries and external power are refused
/// unread, A220ActionExecutor); a flow that cuts engines, the APU or the batteries first checks
/// it is on the ground (and Power-on/Power-off that the engines read stopped) [FO-25]; engine
/// start waits for each engine to reach idle with its starter out; gear is never written (the
/// read-only gear checks end After takeoff and Before landing) [FO-13]; flaps are written ON THE
/// GROUND ONLY (takeoff flap from SimBrief, flaps 0 after landing); landing autobrake, FMS, trims,
/// altimeters and TOGA are the Captain's [FO-2, FO-14]. Controls the definition has no verified
/// write for (equipment cooling, doors, transponder/TCAS mode, autobrake RTO) are Captain items.
/// </summary>
public static class A220FlowDefinitions
{
    public static List<Flow> Build() => new()
    {
        BuildPowerOn(),
        BuildPreflight(),
        BuildBeforeStart(),
        BuildEngineStart(),
        BuildBeforeTaxi(),
        BuildBeforeTakeoff(),
        BuildAfterTakeoff(),
        BuildHighAltitude(),
        BuildDescent(),
        BuildBeforeLanding(),
        BuildAfterLanding(),
        BuildShutdown(),
        BuildPowerOff(),
    };

    // -----------------------------------------------------------------------
    // Power-on (ECL "Power-on"; solo guide §6)
    // -----------------------------------------------------------------------
    private static Flow BuildPowerOn() => new()
    {
        Id = "POWER_UP", Name = "Power-on",
        Description = "Parking brake, batteries, hydraulics, run switches checked off, start mode AUTO, external power, nav and emergency lights.",
        RelatedChecklistGroupIds = new[] { "POWER_UP" },
        Steps = new()
        {
            // Cold-and-dark only: with an engine turning the run-switch checks below would shut it down.
            EnginesStoppedGuard("PU_ENGINES_STOPPED"),
            Also(Done(Skip(SW("PU_PARK", "Parking brake: ON", C.ParkBrake, 1), s => s.IsOn(C.ParkBrake)), "PU_PARK"), "PUC_PARK"),
            // The batteries are toggles (refused while unread), and everything after them needs power:
            // wait for both reads, then a battery that does not come on STOPS the flow rather than go
            // on writing into a dead aircraft.
            WaitForField("PU_BATT_READ", "Battery switches read", S.BatteriesRead, v => v > 0.5, 5,
                onTimeout: FlowStepFailurePolicy.Stop),
            Also(Done(Skip(Stop(SW("PU_BATT1", "Battery 1: AUTO", C.Battery1, 1)), s => s.IsOn(C.Battery1)), "PU_BATT1"), "PUC_BATT1"),
            Also(Done(Skip(Stop(SW("PU_BATT2", "Battery 2: AUTO", C.Battery2, 1)), s => s.IsOn(C.Battery2)), "PU_BATT2"), "PUC_BATT2"),
            // Solo §6.2: let the displays and EICAS initialise before pushing more buttons.
            Wait("PU_DISPLAYS", "Waiting for the displays to initialise", 10),
            Also(Done(Skip(SW("PU_PTU", "PTU: AUTO", C.Ptu, C.Auto), s => s.At(C.Ptu, C.Auto)), "PU_PTU"), "PUC_PTU"),
            Also(Done(Skip(SW("PU_HYD3A", "Hydraulic pump 3A: AUTO", C.Acmp3A, C.Auto), s => s.At(C.Acmp3A, C.Auto)), "PU_HYD3A"), "PUC_HYD3A"),
            Also(Done(Skip(SW("PU_HYD3B", "Hydraulic pump 3B: AUTO", C.Acmp3B, C.Auto), s => s.At(C.Acmp3B, C.Auto)), "PU_HYD3B"), "PUC_HYD3B"),
            Also(Done(Skip(SW("PU_HYD2B", "Hydraulic pump 2B: AUTO", C.Acmp2B, C.Auto), s => s.At(C.Acmp2B, C.Auto)), "PU_HYD2B"), "PUC_HYD2B"),
            // The gear lever is never written: read only, 5 s, skipped aloud if it does not read down.
            Also(Done(Skip(WaitForField("PU_GEAR", "Landing gear lever: DOWN", C.GearLever, v => v >= 0.5, 5),
                s => s.GetValue(C.GearLever) >= 0.5), "PU_GEAR"), "PUC_GEAR"),
            Captain("PU_THRUST", "Thrust levers: IDLE"),
            // After the engines-stopped guard: OFF is the only safe answer, and a switch already off skips.
            Also(Done(Skip(SW("PU_LENG_OFF", "Left engine run switch: OFF", C.LEngRun, 0), s => s.At(C.LEngRun, 0)), "PU_LENG_OFF"), "PUC_LENG"),
            Also(Done(Skip(SW("PU_RENG_OFF", "Right engine run switch: OFF", C.REngRun, 0), s => s.At(C.REngRun, 0)), "PU_RENG_OFF"), "PUC_RENG"),
            // Solo §6.1: the start selector must not be commanding a crank.
            Done(Skip(SW("PU_STARTMODE", "Engine start mode: AUTO", C.StartMode, C.StartModeAuto),
                s => s.At(C.StartMode, C.StartModeAuto)), "PU_STARTMODE"),
            // Solo §6.4: external power for the long setup, when the GPU is there (EFB Ground Equipment).
            Done(LeaveAlone(Skip(SW("PU_EXTPWR", "External power: ON", C.ExtPower, 1), s => s.IsOn(C.ExtPower)),
                s => !s.IsOn(C.ExtPowerAvailable) || !s.IsOn(C.GpuAttached),
                "External power not available: no ground power unit is attached. External power left off. Attach the GPU on the EFB's Ground Equipment page if you want it."),
                "PU_EXTPWR"),
            Done(Skip(SW("PU_NAV", "Navigation lights: ON", C.NavLights, 1), s => s.IsOn(C.NavLights)), "PU_NAV"),
            // Solo §6.5: emergency lighting armed for an occupied aircraft (the vendor's taxi preset: ARM).
            Done(Skip(SW("PU_EMER", "Emergency lights: ARM", C.EmerLights, C.EmerArm), s => s.At(C.EmerLights, C.EmerArm)), "PU_EMER"),
            // ECL sensed INLET_OFF, but no equipment-cooling control is mapped in the definition.
            Captain("PU_COOLING", "Equipment cooling inlet: select AUTO — overhead, right outboard panel, in the cockpit"),
            Captain("PU_ECL", "Electronic checklist on display unit 2"),
        }
    };

    // -----------------------------------------------------------------------
    // Preflight (ECL "Preflight", the not-first-flight path; solo guide §7-8)
    // -----------------------------------------------------------------------
    private static Flow BuildPreflight() => new()
    {
        Id = "PREFLIGHT", Name = "Preflight",
        Description = "Captain items: EFB load, FMS setup, fuel, takeoff performance and V-speeds, altimeters, initial altitude, trim.",
        RelatedChecklistGroupIds = new[] { "PREFLIGHT" },
        Steps = new()
        {
            Captain("PF_EFB", "EFB: import SimBrief, load the aircraft on the Loadsheet page (Shift+T)"),
            Captain("PF_FMS", "FMS: uplink the SimBrief plan into SEC, ACTIVATE SEC, then EXEC (Shift+M)"),
            Captain("PF_FUEL", "FMS fuel page: zero fuel weight, centre of gravity and block fuel"),
            Captain("PF_PERF", "Takeoff performance: SEND TO FMS on the EFB, then SET VSPEEDS on PERF DEP"),
            Captain("PF_ALTIMETERS", "Altimeters: set and cross-checked"),
            Captain("PF_FCP", "Flight control panel: initial cleared altitude set"),
            Captain("PF_TRIM", "Stabilizer trim: set the EFB takeoff figure — Pedestal, Trim"),
        }
    };

    // -----------------------------------------------------------------------
    // Before start (ECL "Before start"; solo guide §9)
    // -----------------------------------------------------------------------
    private static Flow BuildBeforeStart() => new()
    {
        Id = "BEFORE_START", Name = "Before Start",
        Description = "Seat belts, APU start, APU generator and bleed, external power off, doors, beacon.",
        RelatedChecklistGroupIds = new[] { "BEFORE_START" },
        Steps = new()
        {
            Captain("BS_BRIEF", "Departure briefing"),
            Also(Done(Skip(SW("BS_SEATBELTS", "Seat belt signs: ON", C.SeatBelts, C.On), s => s.At(C.SeatBelts, C.On)), "BS_SEATBELTS"), "BSC_BELTS"),
            Done(Skip(SW("BS_NOPED", "No device signs: AUTO", C.NoPed, C.Auto), s => s.At(C.NoPed, C.Auto)), "BS_NOPED"),
            // Solo §9.2: START held at least three seconds, then RUN — the definition's hold-to-start.
            // "Already set" with the APU running, or with RUN selected and the APU already spooling.
            Skip(SW("BS_APU_START", "APU: START", C.ApuSwitch, C.ApuStart, verify: false),
                A220ActionExecutor.ApuStartingOrRunning),
            // Stop on a failed APU start, before external power goes off below.
            Done(WaitForField("BS_APU_RUN", "Waiting for the APU to run", S.ApuRunning, v => v > 0.5, 120,
                onTimeout: FlowStepFailurePolicy.Stop), "BS_APU"),
            Done(Skip(SW("BS_APU_GEN", "APU generator: ON", C.ApuGenOff, 0), s => s.At(C.ApuGenOff, 0)), "BS_APU_GEN"),
            Done(Skip(SW("BS_APU_BLEED", "APU bleed: ON", C.ApuBleedOff, 0), s => s.At(C.ApuBleedOff, 0)), "BS_APU_BLEED"),
            // Solo §9.2: deselect external power once the APU carries the load — never onto the batteries.
            Done(LeaveAlone(Skip(SW("BS_EXTPWR_OFF", "External power: OFF", C.ExtPower, 0), s => s.At(C.ExtPower, 0)),
                s => !s.IsOn(S.ApuGenOn), "The APU generator is not on line, so external power stays connected."),
                "BS_EXTPWR_OFF"),
            Captain("BS_GPU", "Disconnect the GPU and remove the chocks on the EFB's Ground Equipment page when ready"),
            Captain("BS_DOORS", "Doors: closed and locked — EFB Ground Equipment page"),
            // Immediately before pushback or start (solo §9.2). NOTE: the EFB's Auto GPU Disconnect
            // removes the GPU when the beacon comes on, which is why external power is already off.
            Also(Done(Skip(SW("BS_BEACON", "Beacon: ON", C.Beacon, 1), s => s.IsOn(C.Beacon)), "BS_BEACON"), "BSC_BEACON"),
            Captain("BS_PARK", "Parking brake: as required for pushback; obtain pushback and start clearance"),
        }
    };

    // -----------------------------------------------------------------------
    // Engine start (no ECL list; solo guide §10.1-10.2: right engine first)
    // -----------------------------------------------------------------------
    private static Flow BuildEngineStart() => new()
    {
        Id = "ENGINE_START", Name = "Engine Start",
        Description = "Start air checked, start mode AUTO, right engine then left engine, each waited until it is at idle with its starter out.",
        RelatedChecklistGroupIds = new[] { "ENGINE_START" },
        Steps = new()
        {
            // The start needs APU bleed air; stop rather than motor a dry start.
            // A re-run with both engines already running needs no start air.
            Skip(WaitForField("ES_START_AIR", "APU running with its bleed on", S.StartAir, v => v > 0.5, 30,
                    onTimeout: FlowStepFailurePolicy.Stop),
                s => s.IsOn(S.Eng1Running) && s.IsOn(S.Eng2Running)),
            Done(Skip(SW("ES_MODE", "Engine start mode: AUTO", C.StartMode, C.StartModeAuto),
                s => s.At(C.StartMode, C.StartModeAuto)), "ES_MODE"),
            Captain("ES_THRUST", "Thrust levers: IDLE"),
            Done(Skip(SW("ES_RENG", "Right engine run switch: ON", C.REngRun, 1), s => s.IsOn(C.REngRun)), "ES_RENG"),
            // The PW1500G takes about 1 min 40 s to stabilise and ENG START DELAY can be normal
            // (solo §10): never cycle the run switch. 180 s, then the flow stops (the EEC in AUTO
            // aborts a failed start itself) and engine 1 is not started.
            Done(WaitForField("ES_RENG_RUN", "Right engine starting — waiting for a stable start", S.Eng2Running,
                v => v > 0.5, 180, onTimeout: FlowStepFailurePolicy.Stop), "ES_RENG_RUN"),
            Done(Skip(SW("ES_LENG", "Left engine run switch: ON", C.LEngRun, 1), s => s.IsOn(C.LEngRun)), "ES_LENG"),
            Done(WaitForField("ES_LENG_RUN", "Left engine starting — waiting for a stable start", S.Eng1Running,
                v => v > 0.5, 180, onTimeout: FlowStepFailurePolicy.Stop), "ES_LENG_RUN"),
        }
    };

    // -----------------------------------------------------------------------
    // Before taxi (ECL "Before taxi"; solo guide §10.3)
    // -----------------------------------------------------------------------
    private static Flow BuildBeforeTaxi() => new()
    {
        Id = "BEFORE_TAXI", Name = "Before Taxi",
        Description = "Hydraulic pumps AUTO, cowl and wing anti-ice AUTO, takeoff flaps from SimBrief, nose steering on, taxi lights.",
        RelatedChecklistGroupIds = new[] { "BEFORE_TAXI" },
        Steps = new()
        {
            Done(Skip(Multi("BT_HYD", "Hydraulic pumps 3A, 3B and 2B: AUTO",
                    (C.Acmp3A, C.Auto), (C.Acmp3B, C.Auto), (C.Acmp2B, C.Auto)),
                s => s.At(C.Acmp3A, C.Auto) && s.At(C.Acmp3B, C.Auto) && s.At(C.Acmp2B, C.Auto)), "BT_HYD"),
            Captain("BT_APU", "APU: as required — leave it running or switch it off on the APU panel"),
            // "AUTO or ON": a knob the pilot already set ON for icing is left alone.
            Also(Done(Skip(SW("BT_LCOWL", "Left cowl anti-ice: AUTO", C.LCowl, C.Auto), s => s.AutoOrOn(C.LCowl)), "BT_LCOWL"), "BTC_COWL"),
            Also(Done(Skip(SW("BT_RCOWL", "Right cowl anti-ice: AUTO", C.RCowl, C.Auto), s => s.AutoOrOn(C.RCowl)), "BT_RCOWL"), "BTC_COWL"),
            Also(Done(Skip(SW("BT_WING", "Wing anti-ice: AUTO", C.Wing, C.Auto), s => s.AutoOrOn(C.Wing)), "BT_WING"), "BTC_WING"),
            // Takeoff flap from SimBrief; a quiet skip without a plan (FO-20), on the ground only.
            Done(LeaveAlone(Provider("BT_FLAPS", "Flaps: takeoff setting", C.FlapLever,
                    s => { int f = s.TakeoffFlapsDetent(); return f >= 1 ? f : (int?)null; }),
                s => !s.OnTheGround, "Not on the ground, so the flaps are left as they are."), "BT_FLAPS"),
            // Spoken unless the LEVER reads a takeoff detent (never keyed on the plan).
            Skip(Captain("BT_FLAPS_CAPT", "Flaps: set for takeoff"), s => s.IsOn(S.TakeoffFlapsSet)),
            Captain("BT_FCTL", "Flight controls: check"),
            Also(Done(Skip(SW("BT_NOSESTEER", "Nose steering: ON", C.NoseSteerOff, 0), s => s.At(C.NoseSteerOff, 0)), "BT_NOSESTEER"), "BTC_NOSESTEER"),
            Done(Skip(SW("BT_TAXILT", "Taxi lights: WIDE", C.TaxiLights, C.TaxiWide), s => s.At(C.TaxiLights, C.TaxiWide)), "BT_TAXILT"),
            // The definition has no transponder or TCAS mode control.
            Captain("BT_XPDR", "Transponder and TCAS: set for taxi and departure"),
            Captain("BT_EICAS", "EICAS and INFO messages: check"),
        }
    };

    // -----------------------------------------------------------------------
    // Before takeoff (ECL "Before takeoff"; solo guide §11.2, §12.1)
    // -----------------------------------------------------------------------
    private static Flow BuildBeforeTakeoff() => new()
    {
        Id = "BEFORE_TAKEOFF", Name = "Before Takeoff",
        Description = "Run switches confirmed on, Captain items, then strobes and landing lights for the runway.",
        RelatedChecklistGroupIds = new[] { "BEFORE_TAKEOFF" },
        Steps = new()
        {
            // Read only: both run switches ON (the card's first two lines). 5 s, skipped aloud.
            Also(Done(Skip(WaitForField("BTO_ENGINES", "Both engine run switches: ON", S.BothRunOn, v => v > 0.5, 5),
                s => s.IsOn(S.BothRunOn)), "BTOC_LENG"), "BTOC_RENG"),
            Captain("BTO_FMS", "FMS: runway, departure and initial altitude set"),
            Captain("BTO_TRIMS", "Trims: stabilizer and rudder trim set — Pedestal, Trim"),
            // The autobrake RTO detent is unverified (A220EclActionMap), so a Captain item.
            Captain("BTO_AUTOBRAKE", "Autobrake: as required — Main Panel, Gear and Brakes"),
            Captain("BTO_THRUST", "Thrust: checked; TOGA guidance and autothrottle ready"),
            Captain("BTO_CABIN", "Cabin: ready"),
            Done(Skip(SW("BTO_STROBE", "Strobe lights: ON", C.Strobe, 1), s => s.IsOn(C.Strobe)), "BTO_STROBE"),
            Done(Skip(Multi("BTO_LANDING", "Landing lights: ON",
                    (C.LLanding, 1), (C.RLanding, 1), (C.NoseLanding, 1)),
                s => s.IsOn(C.LLanding) && s.IsOn(C.RLanding) && s.IsOn(C.NoseLanding)), "BTO_LANDING"),
            Captain("BTO_RUNWAY", "Runway: confirmed; obtain takeoff clearance"),
        }
    };

    // -----------------------------------------------------------------------
    // After takeoff (ECL "After takeoff"; solo guide §12.4)
    // -----------------------------------------------------------------------
    private static Flow BuildAfterTakeoff() => new()
    {
        Id = "AFTER_TAKEOFF", Name = "After Takeoff",
        Description = "Anti-ice to AUTO, taxi lights off, then checks that the flaps are at 0 and the gear is up. Gear and flaps stay the pilot's.",
        RelatedChecklistGroupIds = new[] { "AFTER_TAKEOFF" },
        Steps = new()
        {
            // AUTO, but a knob the pilot set ON for icing is left alone (as Before Taxi and Descent).
            Also(Done(Skip(SW("AT_LCOWL", "Left cowl anti-ice: AUTO", C.LCowl, C.Auto), s => s.AutoOrOn(C.LCowl)), "AT_LCOWL"), "ATC_LCOWL"),
            Also(Done(Skip(SW("AT_WING", "Wing anti-ice: AUTO", C.Wing, C.Auto), s => s.AutoOrOn(C.Wing)), "AT_WING"), "ATC_WING"),
            Also(Done(Skip(SW("AT_RCOWL", "Right cowl anti-ice: AUTO", C.RCowl, C.Auto), s => s.AutoOrOn(C.RCowl)), "AT_RCOWL"), "ATC_RCOWL"),
            Done(Skip(SW("AT_TAXILT", "Taxi lights: OFF", C.TaxiLights, 0), s => s.At(C.TaxiLights, 0)), "AT_TAXILT"),
            Captain("AT_EICAS", "EICAS: check"),
            // Read only: flaps retract on the F-speeds, by the pilot (no A220 auto-flap schedule).
            Also(Done(Skip(WaitForField("AT_FLAPS_CHECK", "Flaps: 0", C.FlapLever, v => Math.Abs(v) < 0.5, 20),
                s => s.At(C.FlapLever, 0)), "AT_FLAPS"), "ATC_FLAP"),
            // LAST (FO-13): handle up and the gear fully retracted, read only.
            Also(Done(Skip(WaitForField("AT_GEAR_UP_CHECK", "Landing gear: UP", S.GearUp, v => v > 0.5, 20),
                s => s.IsOn(S.GearUp)), "AT_GEAR"), "ATC_GEAR"),
        }
    };

    // -----------------------------------------------------------------------
    // High altitude climb (ECL "High altitude climb check (when climbing above FL350)")
    // -----------------------------------------------------------------------
    private static Flow BuildHighAltitude() => new()
    {
        Id = "HIGH_ALTITUDE", Name = "High Altitude Climb",
        Description = "Climbing above FL350: wing anti-ice OFF, and avoid icing conditions.",
        RelatedChecklistGroupIds = new[] { "HIGH_ALTITUDE" },
        Steps = new()
        {
            Also(Done(Skip(SW("HA_WING", "Wing anti-ice: OFF", C.Wing, C.Off), s => s.At(C.Wing, C.Off)), "HA_WING"), "HAC_WING"),
            Captain("HA_ICING", "Avoid icing conditions"),
        }
    };

    // -----------------------------------------------------------------------
    // Descent and approach (ECL "Descent and approach"; solo guide §14)
    // -----------------------------------------------------------------------
    private static Flow BuildDescent() => new()
    {
        Id = "DESCENT", Name = "Descent and Approach",
        Description = "Wing anti-ice AUTO below FL350, seat belts on, Captain arrival items; the landing autobrake is the Captain's.",
        RelatedChecklistGroupIds = new[] { "DESCENT" },
        Steps = new()
        {
            // AUTO, but a knob the pilot set ON for icing is left alone (flagged in the summary).
            Also(Done(Skip(SW("DC_WING", "Wing anti-ice: AUTO", C.Wing, C.Auto), s => s.AutoOrOn(C.Wing)), "DC_WING"), "DCC_WING"),
            Done(Skip(SW("DC_SEATBELTS", "Seat belt signs: ON", C.SeatBelts, C.On), s => s.At(C.SeatBelts, C.On)), "DC_SEATBELTS"),
            Captain("DC_FMS", "FMS: arrival, approach and landing data set"),
            Captain("DC_MINIMA", "Minima: set"),
            // FO-14: never automated; names the panel location, no suggested setting.
            Captain("DC_AUTOBRAKE", "Set the landing autobrake — Main Panel, Gear and Brakes, Autobrake"),
            Captain("DC_EICAS", "EICAS: check"),
            Captain("DC_BRIEF", "Arrival briefing"),
        }
    };

    // -----------------------------------------------------------------------
    // Before landing (ECL "Before landing"; solo guide §16.2, §18.1)
    // -----------------------------------------------------------------------
    private static Flow BuildBeforeLanding() => new()
    {
        Id = "BEFORE_LANDING", Name = "Before Landing",
        Description = "Altimeters, landing lights, landing flap and cabin, then a check that the gear is down.",
        RelatedChecklistGroupIds = new[] { "BEFORE_LANDING" },
        Steps = new()
        {
            Captain("BL_ALTIMETERS", "Altimeters: set and cross-checked"),
            Done(Skip(Multi("BL_LANDING", "Landing lights: ON",
                    (C.LLanding, 1), (C.RLanding, 1), (C.NoseLanding, 1)),
                s => s.IsOn(C.LLanding) && s.IsOn(C.RLanding) && s.IsOn(C.NoseLanding)), "BL_LANDING"),
            Captain("BL_FLAPS", "Flaps: landing setting indicating"),
            Captain("BL_CABIN", "Cabin: ready"),
            // LAST (FO-13): handle down and the gear fully extended, read only.
            Also(Done(Skip(WaitForField("BL_GEAR_DOWN_CHECK", "Landing gear: DOWN", S.GearDown, v => v > 0.5, 20),
                s => s.IsOn(S.GearDown)), "BL_GEAR"), "BLC_GEAR"),
        }
    };

    // -----------------------------------------------------------------------
    // After landing (ECL "After landing"; solo guide §19.1)
    // -----------------------------------------------------------------------
    private static Flow BuildAfterLanding() => new()
    {
        Id = "AFTER_LANDING", Name = "After Landing",
        Description = "Clear of the runway: flaps 0, strobes and landing lights off, APU start.",
        RelatedChecklistGroupIds = new[] { "AFTER_LANDING" },
        Steps = new()
        {
            OnGroundGuard("AL_ON_GROUND"),
            Also(Done(Skip(SW("AL_FLAPS", "Flaps: 0", C.FlapLever, 0), s => s.At(C.FlapLever, 0)), "AL_FLAPS"), "ALC_FLAP"),
            Done(Skip(SW("AL_STROBE", "Strobe lights: OFF", C.Strobe, 0), s => s.At(C.Strobe, 0)), "AL_STROBE"),
            Done(Skip(Multi("AL_LANDING", "Landing lights: OFF",
                    (C.LLanding, 0), (C.RLanding, 0), (C.NoseLanding, 0)),
                s => s.At(C.LLanding, 0) && s.At(C.RLanding, 0) && s.At(C.NoseLanding, 0)), "AL_LANDING"),
            Done(Skip(SW("AL_TAXILT", "Taxi lights: WIDE", C.TaxiLights, C.TaxiWide), s => s.At(C.TaxiLights, C.TaxiWide)), "AL_TAXILT"),
            Captain("AL_XPDR", "Transponder and TCAS: as required for taxi"),
            // Solo 19.1: start the APU only if no external power will be immediately available at
            // the stand. The FO cannot know that, so it is the Captain's (the Before Start APU line
            // starts it on a tick; Shutdown waits for the APU generator or external power anyway).
            Captain("AL_APU", "APU: start it if no external power will be available at the stand"),
        }
    };

    // -----------------------------------------------------------------------
    // Shutdown (ECL "Shutdown"; solo guide §19.2)
    // -----------------------------------------------------------------------
    private static Flow BuildShutdown() => new()
    {
        Id = "SHUTDOWN", Name = "Shutdown",
        Description = "Parking brake, nose steering off, a power source checked, run switches off, seat belts off, beacon off once the engines have spun down.",
        RelatedChecklistGroupIds = new[] { "SHUTDOWN" },
        Steps = new()
        {
            OnGroundGuard("SD_ON_GROUND"),
            Also(Done(Skip(SW("SD_PARK", "Parking brake: ON", C.ParkBrake, 1), s => s.IsOn(C.ParkBrake)), "SD_PARK"), "SDC_PARK"),
            Also(Done(Skip(SW("SD_NOSESTEER", "Nose steering: OFF", C.NoseSteerOff, 1), s => s.At(C.NoseSteerOff, 1)), "SD_NOSESTEER"), "SDC_NOSESTEER"),
            // The run switches take the engine generators off the buses: APU generator power or
            // external power must be able to carry them first. Two minutes, then Stop with the
            // engines running. Passes at once with both run switches off.
            Skip(WaitForField("SD_POWER_SOURCE", "APU generator or external power on line", S.PowerSource,
                    v => v > 0.5, 120, onTimeout: FlowStepFailurePolicy.Stop),
                s => s.At(C.LEngRun, 0) && s.At(C.REngRun, 0)),
            Also(Done(Skip(SW("SD_LENG", "Left engine run switch: OFF", C.LEngRun, 0), s => s.At(C.LEngRun, 0)), "SD_LENG"), "SDC_LENG"),
            Also(Done(Skip(SW("SD_RENG", "Right engine run switch: OFF", C.REngRun, 0), s => s.At(C.REngRun, 0)), "SD_RENG"), "SDC_RENG"),
            Captain("SD_SLIDES", "Slides: disarmed — check"),
            Also(Done(Skip(SW("SD_SEATBELTS", "Seat belt signs: OFF", C.SeatBelts, C.Off), s => s.At(C.SeatBelts, C.Off)), "SD_SEATBELTS"), "SDC_BELTS"),
            // Solo §19.2: the beacon goes off AFTER both engines have shut down.
            WaitForField("SD_SPOOLDOWN", "Waiting for both engines to spin down", S.EnginesOff, v => v > 0.5, 120),
            Also(Done(Requires(Skip(SW("SD_BEACON", "Beacon: OFF", C.Beacon, 0), s => s.At(C.Beacon, 0)),
                "SD_SPOOLDOWN", "The engines have not read stopped, so the beacon stays on."), "SD_BEACON"), "SDC_BEACON"),
            Done(Skip(SW("SD_TAXILT", "Taxi lights: OFF", C.TaxiLights, 0), s => s.At(C.TaxiLights, 0)), "SD_TAXILT"),
            Captain("SD_GROUND", "Doors and ground equipment as required — EFB Ground Equipment page"),
        }
    };

    // -----------------------------------------------------------------------
    // Power-off (ECL "Power-off"; solo guide §19.3)
    // -----------------------------------------------------------------------
    private static Flow BuildPowerOff() => new()
    {
        Id = "SECURE", Name = "Power-off",
        Description = "Emergency lights and hydraulic pumps off, APU off and waited until stopped, external power off, dome off, batteries off.",
        RelatedChecklistGroupIds = new[] { "SECURE" },
        Steps = new()
        {
            OnGroundGuard("SC_ON_GROUND"),
            EnginesStoppedGuard("SC_ENGINES_STOPPED"),
            Captain("SC_ECL", "Electronic checklist on display unit 2"),
            Captain("SC_COOLING", "Equipment cooling inlet: OFF — overhead, right outboard panel, in the cockpit"),
            Also(Done(Skip(SW("SC_EMER", "Emergency lights: OFF", C.EmerLights, C.Off), s => s.At(C.EmerLights, C.Off)), "SC_EMER"), "SCC_EMER"),
            Also(Done(Skip(SW("SC_HYD3A", "Hydraulic pump 3A: OFF", C.Acmp3A, C.Off), s => s.At(C.Acmp3A, C.Off)), "SC_HYD3A"), "SCC_HYD3A"),
            Also(Done(Skip(SW("SC_HYD3B", "Hydraulic pump 3B: OFF", C.Acmp3B, C.Off), s => s.At(C.Acmp3B, C.Off)), "SC_HYD3B"), "SCC_HYD3B"),
            Also(Done(Skip(SW("SC_HYD2B", "Hydraulic pump 2B: OFF", C.Acmp2B, C.Off), s => s.At(C.Acmp2B, C.Off)), "SC_HYD2B"), "SCC_HYD2B"),
            Also(Done(Skip(SW("SC_APU", "APU: OFF", C.ApuSwitch, C.ApuOff), s => s.At(C.ApuSwitch, C.ApuOff)), "SC_APU"), "SCC_APU"),
            // Solo §19.3: let the APU's shutdown and cooling complete before removing all power.
            // Passes at once for an APU that never ran (RPM 0, door closed).
            WaitForField("SC_APU_WAIT", "APU stopped and its door closed", S.ApuShutDown, v => v > 0.5, 180),
            Also(Done(Skip(SW("SC_EXTPWR", "External power: OFF", C.ExtPower, 0), s => s.At(C.ExtPower, 0)), "SC_EXTPWR"), "SCC_EXTPWR"),
            Also(Done(Skip(SW("SC_DOME", "Dome light: OFF", C.Dome, 0), s => s.At(C.Dome, 0)), "SC_DOME"), "SCC_DOME"),
            Also(Done(Requires(Skip(SW("SC_BATT1", "Battery 1: OFF", C.Battery1, 0), s => s.At(C.Battery1, 0)),
                "SC_APU_WAIT", "The APU has not read shut down, so the batteries stay on."), "SC_BATT1"), "SCC_BATT1"),
            Also(Done(Requires(Skip(SW("SC_BATT2", "Battery 2: OFF", C.Battery2, 0), s => s.At(C.Battery2, 0)),
                "SC_APU_WAIT", "The APU has not read shut down, so the batteries stay on."), "SC_BATT2"), "SCC_BATT2"),
        }
    };

    // -----------------------------------------------------------------------
    // Step builders
    // -----------------------------------------------------------------------

    // Every write is VERIFIED on the key it wrote (each key the FO writes is also its read-back:
    // A220FoControls), so "done" means the control read back at the target within FlowManager's
    // verify window. The one exception is APU START: the definition releases it to RUN after the
    // hold, so START never reads back; the wait for the APU to run that follows is its check.
    private static Step SW(string id, string label, string key, int target, bool verify = true) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.SetSwitch,
        EventName = key, TargetValue = target, FailurePolicy = FlowStepFailurePolicy.Skip,
        VerifyFieldName = verify ? key : null,
        VerifyCondition = verify ? v => Math.Abs(v - target) < 0.5 : null,
    };

    // The SimBrief flap is verified as "the lever reads a takeoff detent".
    private static Step Provider(string id, string label, string key, Func<A220StateEvaluator, int?> provider) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.SetSwitch,
        EventName = key, TargetValueProvider = provider, FailurePolicy = FlowStepFailurePolicy.Skip,
        VerifyFieldName = S.TakeoffFlapsSet, VerifyCondition = v => v > 0.5,
    };

    private static Step Stop(Step step) { step.FailurePolicy = FlowStepFailurePolicy.Stop; return step; }

    private static Step Multi(string id, string label, params (string Key, int? Target)[] actions) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.SetSwitchMultiple,
        MultiActions = actions.ToList(), FailurePolicy = FlowStepFailurePolicy.Skip,
    };

    private static Step Wait(string id, string label, int seconds) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.WaitSeconds, WaitSeconds = seconds,
    };

    private static Step WaitForField(string id, string label, string field, Func<double, bool> condition, int timeoutSec,
        FlowStepFailurePolicy onTimeout = FlowStepFailurePolicy.Skip) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.WaitForCondition,
        ConditionFieldName = field, Condition = condition, TimeoutSeconds = timeoutSec, FailurePolicy = onTimeout,
    };

    private static Step Captain(string id, string label) => new()
    {
        Id = id, Label = label, ActionType = FlowStepActionType.CaptainReminder, ReminderText = label,
    };

    private static Step Skip(Step step, Func<A220StateEvaluator, bool> cond) { step.SkipCondition = cond; return step; }
    private static Step Done(Step step, string itemId) { step.CompletesChecklistItemId = itemId; return step; }
    private static Step Also(Step step, params string[] ids) { step.AlsoCompletesChecklistItemIds = ids; return step; }

    private static Step LeaveAlone(Step step, Func<A220StateEvaluator, bool> when, string text)
    {
        step.LeaveAloneWhen = when;
        step.LeaveAloneText = text;
        return step;
    }

    private static Step Requires(Step step, string stepId, string skipText)
    {
        step.RequiresStepId = stepId;
        step.RequiresStepSkipText = skipText;
        return step;
    }

    // Stops a cold-and-dark flow unless both engines read stopped (N2 below 10 %; unread fails).
    private static Step EnginesStoppedGuard(string id) =>
        WaitForField(id, "Engines stopped", S.EnginesOff, v => v > 0.5, 5, onTimeout: FlowStepFailurePolicy.Stop);

    // Stops a flow that cuts engines, the APU or batteries unless the aircraft reads on the ground.
    private static Step OnGroundGuard(string id) =>
        WaitForField(id, "On the ground", C.OnGround, v => v > 0.5, 5, onTimeout: FlowStepFailurePolicy.Stop);
}
