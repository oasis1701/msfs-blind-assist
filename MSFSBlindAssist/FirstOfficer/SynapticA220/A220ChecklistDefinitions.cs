using MSFSBlindAssist.FirstOfficer.Models;
using C = MSFSBlindAssist.FirstOfficer.SynapticA220.A220FoControls;
using S = MSFSBlindAssist.FirstOfficer.SynapticA220.A220StateEvaluator;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

using Item = Models.ChecklistItem<A220ActionExecutor, A220StateEvaluator>;
using Group = Models.ChecklistGroup<A220ActionExecutor, A220StateEvaluator>;
using CheckFn = System.Func<A220ActionExecutor, A220StateEvaluator, System.Threading.Tasks.Task>;

/// <summary>
/// Synaptic A220-300 First Officer checklists, two layers (the template's model):
///  - ACTION groups (Id = the flow's Id) mirror <see cref="A220FlowDefinitions"/> step for step:
///    ticking a line fires the SAME write the flow makes, and the line auto-ticks from live state;
///  - READ-BACK groups (*_CL) are the aircraft's OWN electronic normal checklists, challenge and
///    response verbatim from the stock pack
///    <c>inibuilds-aircraft-a220\Config\Default\checklists.json</c> (ECL_BCS3_SYN_072826_KG — the
///    same text the live ECL window, Ctrl+Shift+C, and Checklists/A220_Checklist.txt show), in its
///    order, action-free (FO-3). A line the pack SENSES auto-detects on the control
///    <see cref="A220EclActionMap"/> maps that sensed state to (<see cref="C.Sensed"/>), so this
///    list and the live ECL test the same switch; a line it does not sense, or whose sensed state
///    has no verified control, is a line the pilot confirms.
/// Every auto line is RevertToState. Preflight's read-back is the pack's not-first-flight path,
/// with the first-flight-of-the-day items as one line; Shutdown's optional flight control test and
/// the Partial power-off list are left out (the full Power-off list is carried).
/// </summary>
public static class A220ChecklistDefinitions
{
    public static List<Group> Build() => new()
    {
        BuildPowerOn(), BuildPowerOnCL(),
        BuildPreflight(), BuildPreflightCL(),
        BuildBeforeStart(), BuildBeforeStartCL(),
        BuildEngineStart(),
        BuildBeforeTaxi(), BuildBeforeTaxiCL(),
        BuildBeforeTakeoff(), BuildBeforeTakeoffCL(),
        BuildAfterTakeoff(), BuildAfterTakeoffCL(),
        BuildHighAltitude(), BuildHighAltitudeCL(),
        BuildDescent(), BuildDescentCL(),
        BuildBeforeLanding(), BuildBeforeLandingCL(),
        BuildAfterLanding(), BuildAfterLandingCL(),
        BuildAfterGoAroundCL(),
        BuildShutdown(), BuildShutdownCL(),
        BuildPowerOff(), BuildPowerOffCL(),
    };

    // ---------------------------------------------------------------- Power-on
    private static Group BuildPowerOn() => new()
    {
        Id = "POWER_UP", Name = "Power-on",
        Items = new()
        {
            Set("PU_PARK", "POWER_UP", "Parking brake: ON", C.ParkBrake, 1),
            Set("PU_BATT1", "POWER_UP", "Battery 1: AUTO", C.Battery1, 1),
            Set("PU_BATT2", "POWER_UP", "Battery 2: AUTO", C.Battery2, 1),
            Set("PU_PTU", "POWER_UP", "PTU: AUTO", C.Ptu, C.Auto),
            Set("PU_HYD3A", "POWER_UP", "Hydraulic pump 3A: AUTO", C.Acmp3A, C.Auto),
            Set("PU_HYD3B", "POWER_UP", "Hydraulic pump 3B: AUTO", C.Acmp3B, C.Auto),
            Set("PU_HYD2B", "POWER_UP", "Hydraulic pump 2B: AUTO", C.Acmp2B, C.Auto),
            Auto("PU_GEAR", "POWER_UP", "Landing gear lever: DOWN", C.GearLever, v => v >= 0.5, action: null),
            Reminder("PU_THRUST", "POWER_UP", "Thrust levers: IDLE"),
            EngineOff(Set("PU_LENG_OFF", "POWER_UP", "Left engine run switch: OFF", C.LEngRun, 0)),
            EngineOff(Set("PU_RENG_OFF", "POWER_UP", "Right engine run switch: OFF", C.REngRun, 0)),
            Set("PU_STARTMODE", "POWER_UP", "Engine start mode: AUTO", C.StartMode, C.StartModeAuto),
            LeaveAlone(Set("PU_EXTPWR", "POWER_UP", "External power: ON (if available)", C.ExtPower, 1),
                s => !s.IsOn(C.ExtPowerAvailable) || !s.IsOn(C.GpuAttached),
                "No ground power unit is attached, so external power is left off."),
            Set("PU_NAV", "POWER_UP", "Navigation lights: ON", C.NavLights, 1),
            Set("PU_EMER", "POWER_UP", "Emergency lights: ARM", C.EmerLights, C.EmerArm),
            Reminder("PU_COOLING", "POWER_UP", "Equipment cooling inlet: select AUTO — overhead, right outboard panel, in the cockpit"),
            Reminder("PU_ECL", "POWER_UP", "Electronic checklist on display unit 2"),
        }
    };

    private static Group BuildPowerOnCL() => new()
    {
        Id = "POWER_UP_CL", Name = "Power-on Checklist",
        Items = new()
        {
            Sensed("PUC_PARK", "POWER_UP_CL", "PARK BRAKE: ON", "PARK_BRAKE_ON"),
            Sensed("PUC_BATT1", "POWER_UP_CL", "BATT 1: AUTO", "BATT_1_AUTO"),
            Sensed("PUC_BATT2", "POWER_UP_CL", "BATT 2: AUTO", "BATT_2_AUTO"),
            Reminder("PUC_ECL", "POWER_UP_CL", "ECL: DU 2"),
            Sensed("PUC_PTU", "POWER_UP_CL", "PTU: AUTO", "HYD_PTU_AUTO"),
            Sensed("PUC_HYD3A", "POWER_UP_CL", "HYD 3A: AUTO", "HYD_3A_AUTO"),
            Sensed("PUC_HYD3B", "POWER_UP_CL", "HYD 3B: AUTO", "HYD_3B_AUTO"),
            Sensed("PUC_HYD2B", "POWER_UP_CL", "HYD 2B: AUTO", "HYD_2B_AUTO"),
            Sensed("PUC_GEAR", "POWER_UP_CL", "Landing gear lever: DN", "LANDING_GEAR_LEVER_DOWN"),
            Reminder("PUC_THRUST", "POWER_UP_CL", "Thrust levers: IDLE"),   // sensed THRUST_LEVERS_IDLE: a hardware axis, no mapped read
            Sensed("PUC_LENG", "POWER_UP_CL", "L ENG RUN: OFF", "L_ENG_RUN_ON", inverted: true),
            // The shipped pack senses this line on L_ENG_RUN_ON too — a vendor slip; the right switch is read.
            Sensed("PUC_RENG", "POWER_UP_CL", "R ENG RUN: OFF", "R_ENG_RUN_ON", inverted: true),
            Reminder("PUC_APU_EXT", "POWER_UP_CL", "APU or EXT PWR: As required"),
            Reminder("PUC_COOLING", "POWER_UP_CL", "EQUIP COOLING, INLET: Select auto"),   // INLET_OFF is mapped now, but the First Officer does not poll the inlet yet
        }
    };

    // ---------------------------------------------------------------- Preflight
    private static Group BuildPreflight() => new()
    {
        Id = "PREFLIGHT", Name = "Preflight",
        Items = new()
        {
            Reminder("PF_EFB", "PREFLIGHT", "EFB: import SimBrief, load the aircraft on the Loadsheet page (Shift+T)"),
            Reminder("PF_FMS", "PREFLIGHT", "FMS: uplink the SimBrief plan into SEC, ACTIVATE SEC, then EXEC (Shift+M)"),
            Reminder("PF_FUEL", "PREFLIGHT", "FMS fuel page: zero fuel weight, centre of gravity and block fuel"),
            Reminder("PF_PERF", "PREFLIGHT", "Takeoff performance: SEND TO FMS on the EFB, then SET VSPEEDS on PERF DEP"),
            Reminder("PF_ALTIMETERS", "PREFLIGHT", "Altimeters: set and cross-checked"),
            Reminder("PF_FCP", "PREFLIGHT", "Flight control panel: initial cleared altitude set"),
            Reminder("PF_TRIM", "PREFLIGHT", "Stabilizer trim: set the EFB takeoff figure — Pedestal, Trim"),
        }
    };

    private static Group BuildPreflightCL() => new()
    {
        Id = "PREFLIGHT_CL", Name = "Preflight Checklist",
        Items = new()
        {
            Reminder("PFC_FIRST", "PREFLIGHT_CL", "First flight of the day only: ice detector test, circuit breakers, rudder trim and oxygen masks checked"),
            Reminder("PFC_DOCS", "PREFLIGHT_CL", "Airplane documents: On board and checked"),
            Reminder("PFC_OEB", "PREFLIGHT_CL", "Operations Engineering Bulletins (OEB): Checked"),
            Reminder("PFC_EMER_EQUIP", "PREFLIGHT_CL", "Emergency equipment: Checked"),
            Reminder("PFC_PINS", "PREFLIGHT_CL", "Gear pins: On board"),
            Reminder("PFC_OVHD", "PREFLIGHT_CL", "Overhead panel: Checked"),
            Reminder("PFC_GLARE", "PREFLIGHT_CL", "Glareshield: Checked"),
            Reminder("PFC_DISPLAYS", "PREFLIGHT_CL", "Displays: Checked"),
            Reminder("PFC_EICAS", "PREFLIGHT_CL", "EICAS and INFO: Checked"),
            Reminder("PFC_ALT", "PREFLIGHT_CL", "Altimeters: Set and cross-checked"),
            Reminder("PFC_CENTER", "PREFLIGHT_CL", "Center panel: Checked"),
            Reminder("PFC_PEDESTAL", "PREFLIGHT_CL", "Pedestal: Checked"),
            Reminder("PFC_SIDESTICKS", "PREFLIGHT_CL", "Sidesticks: Checked"),
        }
    };

    // ---------------------------------------------------------------- Before start
    private static Group BuildBeforeStart() => new()
    {
        Id = "BEFORE_START", Name = "Before Start",
        Items = new()
        {
            Reminder("BS_BRIEF", "BEFORE_START", "Departure briefing"),
            Set("BS_SEATBELTS", "BEFORE_START", "Seat belt signs: ON", C.SeatBelts, C.On),
            Set("BS_NOPED", "BEFORE_START", "No device signs: AUTO", C.NoPed, C.Auto),
            // The APU line is the APU RUNNING; its tick holds open for the spool-up (FO-11).
            Auto("BS_APU", "BEFORE_START", "APU: running", S.ApuRunning, v => v > 0.5, (e, s) => e.StartApuAsync(s)),
            Set("BS_APU_GEN", "BEFORE_START", "APU generator: ON", C.ApuGenOff, 0),
            Set("BS_APU_BLEED", "BEFORE_START", "APU bleed: ON", C.ApuBleedOff, 0),
            LeaveAlone(Set("BS_EXTPWR_OFF", "BEFORE_START", "External power: OFF", C.ExtPower, 0),
                s => !s.IsOn(S.ApuGenOn), "The APU generator is not on line, so external power stays connected."),
            Reminder("BS_GPU", "BEFORE_START", "Disconnect the GPU and remove the chocks on the EFB's Ground Equipment page when ready"),
            Reminder("BS_DOORS", "BEFORE_START", "Doors: closed and locked — EFB Ground Equipment page"),
            Set("BS_BEACON", "BEFORE_START", "Beacon: ON", C.Beacon, 1),
            Reminder("BS_PARK", "BEFORE_START", "Parking brake: as required for pushback; obtain pushback and start clearance"),
        }
    };

    private static Group BuildBeforeStartCL() => new()
    {
        Id = "BEFORE_START_CL", Name = "Before Start Checklist",
        Items = new()
        {
            Reminder("BSC_BRIEF", "BEFORE_START_CL", "Departure briefing: Complete"),
            Reminder("BSC_APU_EXT", "BEFORE_START_CL", "APU or EXT PWR: As required"),
            Sensed("BSC_BELTS", "BEFORE_START_CL", "SEAT BELTS: ON", "SEAT_BELTS_ON"),
            Reminder("BSC_DOORS", "BEFORE_START_CL", "Doors: Closed and locked"),   // sensed ALL_DOORS_CLOSED: not mapped
            Sensed("BSC_BEACON", "BEFORE_START_CL", "BEACON: ON", "BEACON_LTS_ON"),
            Reminder("BSC_PARK", "BEFORE_START_CL", "PARK BRAKE: As required"),
        }
    };

    // ---------------------------------------------------------------- Engine start
    private static Group BuildEngineStart() => new()
    {
        Id = "ENGINE_START", Name = "Engine Start",
        Items = new()
        {
            Set("ES_MODE", "ENGINE_START", "Engine start mode: AUTO", C.StartMode, C.StartModeAuto),
            Reminder("ES_THRUST", "ENGINE_START", "Thrust levers: IDLE"),
            Set("ES_RENG", "ENGINE_START", "Right engine run switch: ON", C.REngRun, 1),
            Auto("ES_RENG_RUN", "ENGINE_START", "Right engine: running", S.Eng2Running, v => v > 0.5, action: null),
            Set("ES_LENG", "ENGINE_START", "Left engine run switch: ON", C.LEngRun, 1),
            Auto("ES_LENG_RUN", "ENGINE_START", "Left engine: running", S.Eng1Running, v => v > 0.5, action: null),
        }
    };

    // ---------------------------------------------------------------- Before taxi
    private static Group BuildBeforeTaxi() => new()
    {
        Id = "BEFORE_TAXI", Name = "Before Taxi",
        Items = new()
        {
            Auto("BT_HYD", "BEFORE_TAXI", "Hydraulic pumps 3A, 3B and 2B: AUTO", C.Acmp3A, v => Pos(v, C.Auto),
                new[] { C.Acmp3B, C.Acmp2B },
                async (e, _) =>
                {
                    await e.Set(C.Acmp3A, C.Auto);
                    await e.Set(C.Acmp3B, C.Auto);
                    await e.Set(C.Acmp2B, C.Auto);
                }),
            Reminder("BT_APU", "BEFORE_TAXI", "APU: as required — leave it running or switch it off on the APU panel"),
            AutoOrOnSet("BT_LCOWL", "BEFORE_TAXI", "Left cowl anti-ice: AUTO", C.LCowl),
            AutoOrOnSet("BT_RCOWL", "BEFORE_TAXI", "Right cowl anti-ice: AUTO", C.RCowl),
            AutoOrOnSet("BT_WING", "BEFORE_TAXI", "Wing anti-ice: AUTO", C.Wing),
            // The tick sets the SimBrief takeoff flap; with no plan it does nothing and the line stays open.
            LeaveAlone(Auto("BT_FLAPS", "BEFORE_TAXI", "Flaps: takeoff setting", S.TakeoffFlapsSet, v => v > 0.5,
                    async (e, s) => { int f = s.TakeoffFlapsDetent(); if (f >= 1) await e.Set(C.FlapLever, f); },
                    live: s => s.FlapsText()),
                s => !s.OnTheGround, "Not on the ground, so the flaps are left as they are."),
            Reminder("BT_FLAPS_CAPT", "BEFORE_TAXI", "Flaps: set for takeoff"),
            Reminder("BT_FCTL", "BEFORE_TAXI", "Flight controls: check"),
            Set("BT_NOSESTEER", "BEFORE_TAXI", "Nose steering: ON", C.NoseSteerOff, 0),
            Set("BT_TAXILT", "BEFORE_TAXI", "Taxi lights: WIDE", C.TaxiLights, C.TaxiWide),
            Reminder("BT_XPDR", "BEFORE_TAXI", "Transponder and TCAS: set for taxi and departure"),
            Reminder("BT_EICAS", "BEFORE_TAXI", "EICAS and INFO messages: check"),
        }
    };

    private static Group BuildBeforeTaxiCL() => new()
    {
        Id = "BEFORE_TAXI_CL", Name = "Before Taxi Checklist",
        Items = new()
        {
            Reminder("BTC_APU", "BEFORE_TAXI_CL", "APU: As required"),
            Auto("BTC_COWL", "BEFORE_TAXI_CL", "ANTI-ICE, COWL: AUTO or ON", C.LCowl, v => v > 0.5, new[] { C.RCowl }, action: null),
            Auto("BTC_WING", "BEFORE_TAXI_CL", "ANTI-ICE, WING: AUTO or ON", C.Wing, v => v > 0.5, action: null),
            Reminder("BTC_FLAPS", "BEFORE_TAXI_CL", "FLAP: selected", s => s.FlapsText()),
            Reminder("BTC_FCTL", "BEFORE_TAXI_CL", "Flight controls: Checked"),
            Sensed("BTC_NOSESTEER", "BEFORE_TAXI_CL", "NOSE STEER: Select on", "NOSE_STEER_OFF", inverted: true),
            Reminder("BTC_EICAS", "BEFORE_TAXI_CL", "EICAS and INFO: Checked"),
        }
    };

    // ---------------------------------------------------------------- Before takeoff
    private static Group BuildBeforeTakeoff() => new()
    {
        Id = "BEFORE_TAKEOFF", Name = "Before Takeoff",
        Items = new()
        {
            Reminder("BTO_FMS", "BEFORE_TAKEOFF", "FMS: runway, departure and initial altitude set"),
            Reminder("BTO_TRIMS", "BEFORE_TAKEOFF", "Trims: stabilizer and rudder trim set — Pedestal, Trim"),
            Reminder("BTO_AUTOBRAKE", "BEFORE_TAKEOFF", "Autobrake: as required — Main Panel, Gear and Brakes"),
            Reminder("BTO_THRUST", "BEFORE_TAKEOFF", "Thrust: checked; TOGA guidance and autothrottle ready"),
            Reminder("BTO_CABIN", "BEFORE_TAKEOFF", "Cabin: ready"),
            Set("BTO_STROBE", "BEFORE_TAKEOFF", "Strobe lights: ON", C.Strobe, 1),
            Auto("BTO_LANDING", "BEFORE_TAKEOFF", "Landing lights: ON", C.LLanding, v => v > 0.5,
                new[] { C.RLanding, C.NoseLanding }, (e, _) => e.SetLandingLights(true)),
            Reminder("BTO_RUNWAY", "BEFORE_TAKEOFF", "Runway: confirmed; obtain takeoff clearance"),
        }
    };

    private static Group BuildBeforeTakeoffCL() => new()
    {
        Id = "BEFORE_TAKEOFF_CL", Name = "Before Takeoff Checklist",
        Items = new()
        {
            Sensed("BTOC_LENG", "BEFORE_TAKEOFF_CL", "L ENG run: ON", "L_ENG_RUN_ON"),
            Sensed("BTOC_RENG", "BEFORE_TAKEOFF_CL", "R ENG run: ON", "R_ENG_RUN_ON"),
            Reminder("BTOC_APUBLEED", "BEFORE_TAKEOFF_CL", "APU BLEED: As required"),
            Reminder("BTOC_FMS", "BEFORE_TAKEOFF_CL", "FMS: Set"),
            Reminder("BTOC_TRIMS", "BEFORE_TAKEOFF_CL", "Trims: Set"),
            Reminder("BTOC_FLAP", "BEFORE_TAKEOFF_CL", "FLAP: Set", s => s.FlapsText()),
            Reminder("BTOC_ANTIICE", "BEFORE_TAKEOFF_CL", "Anti-ice: Set"),
            Reminder("BTOC_AUTOBRAKE", "BEFORE_TAKEOFF_CL", "AUTOBRAKE: As required"),
            Reminder("BTOC_EICAS", "BEFORE_TAKEOFF_CL", "EICAS and INFO: Checked"),
            Reminder("BTOC_THRUST", "BEFORE_TAKEOFF_CL", "Thrust: Checked"),
            Reminder("BTOC_RUNWAY", "BEFORE_TAKEOFF_CL", "Runway: confirmed"),
            Reminder("BTOC_CABIN", "BEFORE_TAKEOFF_CL", "Cabin: Ready"),
        }
    };

    // ---------------------------------------------------------------- After takeoff
    private static Group BuildAfterTakeoff() => new()
    {
        Id = "AFTER_TAKEOFF", Name = "After Takeoff",
        Items = new()
        {
            AutoOrOnSet("AT_LCOWL", "AFTER_TAKEOFF", "Left cowl anti-ice: AUTO", C.LCowl),
            AutoOrOnSet("AT_WING", "AFTER_TAKEOFF", "Wing anti-ice: AUTO", C.Wing),
            AutoOrOnSet("AT_RCOWL", "AFTER_TAKEOFF", "Right cowl anti-ice: AUTO", C.RCowl),
            Set("AT_TAXILT", "AFTER_TAKEOFF", "Taxi lights: OFF", C.TaxiLights, 0),
            Reminder("AT_EICAS", "AFTER_TAKEOFF", "EICAS: check"),
            // Read only: the flaps and the gear are the pilot's in flight (no CheckAction).
            Auto("AT_FLAPS", "AFTER_TAKEOFF", "Flaps: 0", C.FlapLever, v => Pos(v, 0), action: null),
            Auto("AT_GEAR", "AFTER_TAKEOFF", "Landing gear: UP", S.GearUp, v => v > 0.5, action: null),
        }
    };

    private static Group BuildAfterTakeoffCL() => new()
    {
        Id = "AFTER_TAKEOFF_CL", Name = "After Takeoff Checklist",
        Items = new()
        {
            Auto("ATC_GEAR", "AFTER_TAKEOFF_CL", "Landing gear: UP", S.GearUp, v => v > 0.5, action: null),
            Sensed("ATC_FLAP", "AFTER_TAKEOFF_CL", "FLAP: 0", "SLAT_FLAP_LEVER_0"),
            // The pack senses *_AUTO; ON (set for icing, which the flow leaves alone) is accepted too.
            Auto("ATC_LCOWL", "AFTER_TAKEOFF_CL", "ANTI-ICE, L COWL: AUTO", C.LCowl, v => v > 0.5, action: null),
            Auto("ATC_WING", "AFTER_TAKEOFF_CL", "ANTI-ICE, WING: AUTO", C.Wing, v => v > 0.5, action: null),
            Auto("ATC_RCOWL", "AFTER_TAKEOFF_CL", "ANTI-ICE, R COWL: AUTO", C.RCowl, v => v > 0.5, action: null),
            Reminder("ATC_EICAS", "AFTER_TAKEOFF_CL", "EICAS: Checked"),
        }
    };

    // ---------------------------------------------------------------- High altitude climb
    private static Group BuildHighAltitude() => new()
    {
        Id = "HIGH_ALTITUDE", Name = "High Altitude Climb",
        Items = new()
        {
            Set("HA_WING", "HIGH_ALTITUDE", "Wing anti-ice: OFF", C.Wing, C.Off),
            Reminder("HA_ICING", "HIGH_ALTITUDE", "Avoid icing conditions"),
        }
    };

    private static Group BuildHighAltitudeCL() => new()
    {
        Id = "HIGH_ALTITUDE_CL", Name = "High Altitude Climb Check (when climbing above FL350)",
        Items = new()
        {
            Sensed("HAC_WING", "HIGH_ALTITUDE_CL", "ANTI-ICE, WING: OFF", "WING_OFF"),
            Reminder("HAC_ICING", "HIGH_ALTITUDE_CL", "Avoid icing conditions."),
        }
    };

    // ---------------------------------------------------------------- Descent and approach
    private static Group BuildDescent() => new()
    {
        Id = "DESCENT", Name = "Descent and Approach",
        Items = new()
        {
            AutoOrOnSet("DC_WING", "DESCENT", "Wing anti-ice: AUTO", C.Wing),
            Set("DC_SEATBELTS", "DESCENT", "Seat belt signs: ON", C.SeatBelts, C.On),
            Reminder("DC_FMS", "DESCENT", "FMS: arrival, approach and landing data set"),
            Reminder("DC_MINIMA", "DESCENT", "Minima: set"),
            Reminder("DC_AUTOBRAKE", "DESCENT", "Set the landing autobrake — Main Panel, Gear and Brakes, Autobrake"),
            Reminder("DC_EICAS", "DESCENT", "EICAS: check"),
            Reminder("DC_BRIEF", "DESCENT", "Arrival briefing"),
        }
    };

    private static Group BuildDescentCL() => new()
    {
        Id = "DESCENT_CL", Name = "Descent and Approach Checklist",
        Items = new()
        {
            // The pack senses WING_AUTO; ON (icing) is accepted too (see A220FlowDefinitions).
            Auto("DCC_WING", "DESCENT_CL", "ANTI-ICE, WING (below FL350): AUTO", C.Wing, v => v > 0.5, action: null),
            Reminder("DCC_FMS", "DESCENT_CL", "FMS: Set"),
            Reminder("DCC_MINIMA", "DESCENT_CL", "Minima: Set"),
            Reminder("DCC_AUTOBRAKE", "DESCENT_CL", "AUTOBRAKE: As required"),
            Reminder("DCC_EICAS", "DESCENT_CL", "EICAS: Checked"),
            Reminder("DCC_BRIEF", "DESCENT_CL", "Arrival briefing: Complete"),
        }
    };

    // ---------------------------------------------------------------- Before landing
    private static Group BuildBeforeLanding() => new()
    {
        Id = "BEFORE_LANDING", Name = "Before Landing",
        Items = new()
        {
            Reminder("BL_ALTIMETERS", "BEFORE_LANDING", "Altimeters: set and cross-checked"),
            Auto("BL_LANDING", "BEFORE_LANDING", "Landing lights: ON", C.LLanding, v => v > 0.5,
                new[] { C.RLanding, C.NoseLanding }, (e, _) => e.SetLandingLights(true)),
            Reminder("BL_FLAPS", "BEFORE_LANDING", "Flaps: landing setting indicating", s => s.FlapsText()),
            Reminder("BL_CABIN", "BEFORE_LANDING", "Cabin: ready"),
            Auto("BL_GEAR", "BEFORE_LANDING", "Landing gear: DOWN", S.GearDown, v => v > 0.5, action: null),
        }
    };

    private static Group BuildBeforeLandingCL() => new()
    {
        Id = "BEFORE_LANDING_CL", Name = "Before Landing Checklist",
        Items = new()
        {
            Reminder("BLC_ALT", "BEFORE_LANDING_CL", "Altimeters: Set and cross-checked"),
            Auto("BLC_GEAR", "BEFORE_LANDING_CL", "Landing gear: DN", S.GearDown, v => v > 0.5, action: null),
            Reminder("BLC_FLAP", "BEFORE_LANDING_CL", "FLAP: indicating", s => s.FlapsText()),
            Reminder("BLC_CABIN", "BEFORE_LANDING_CL", "Cabin: Ready"),
        }
    };

    // ---------------------------------------------------------------- After landing
    private static Group BuildAfterLanding() => new()
    {
        Id = "AFTER_LANDING", Name = "After Landing",
        Items = new()
        {
            Ground(Set("AL_FLAPS", "AFTER_LANDING", "Flaps: 0", C.FlapLever, 0)),
            Set("AL_STROBE", "AFTER_LANDING", "Strobe lights: OFF", C.Strobe, 0),
            Auto("AL_LANDING", "AFTER_LANDING", "Landing lights: OFF", C.LLanding, v => v < 0.5,
                new[] { C.RLanding, C.NoseLanding }, (e, _) => e.SetLandingLights(false)),
            Set("AL_TAXILT", "AFTER_LANDING", "Taxi lights: WIDE", C.TaxiLights, C.TaxiWide),
            Reminder("AL_XPDR", "AFTER_LANDING", "Transponder and TCAS: as required for taxi"),
            Reminder("AL_APU", "AFTER_LANDING", "APU: start it if no external power will be available at the stand"),
        }
    };

    private static Group BuildAfterLandingCL() => new()
    {
        Id = "AFTER_LANDING_CL", Name = "After Landing Checklist",
        Items = new()
        {
            Sensed("ALC_FLAP", "AFTER_LANDING_CL", "FLAP: 0", "SLAT_FLAP_LEVER_0"),
        }
    };

    // ---------------------------------------------------------------- After go-around (read-back only)
    private static Group BuildAfterGoAroundCL() => new()
    {
        Id = "AFTER_GO_AROUND_CL", Name = "After Go-around Checklist",
        Items = new()
        {
            Auto("AGC_GEAR", "AFTER_GO_AROUND_CL", "Landing gear: UP", S.GearUp, v => v > 0.5, action: null),
            Sensed("AGC_FLAP", "AFTER_GO_AROUND_CL", "FLAP: 0", "SLAT_FLAP_LEVER_0"),
            Reminder("AGC_EICAS", "AFTER_GO_AROUND_CL", "EICAS: Checked"),
        }
    };

    // ---------------------------------------------------------------- Shutdown
    private static Group BuildShutdown() => new()
    {
        Id = "SHUTDOWN", Name = "Shutdown",
        Items = new()
        {
            Set("SD_PARK", "SHUTDOWN", "Parking brake: ON", C.ParkBrake, 1),
            Set("SD_NOSESTEER", "SHUTDOWN", "Nose steering: OFF", C.NoseSteerOff, 1),
            EngineCut(Set("SD_LENG", "SHUTDOWN", "Left engine run switch: OFF", C.LEngRun, 0)),
            EngineCut(Set("SD_RENG", "SHUTDOWN", "Right engine run switch: OFF", C.REngRun, 0)),
            Reminder("SD_SLIDES", "SHUTDOWN", "Slides: disarmed — check"),
            Set("SD_SEATBELTS", "SHUTDOWN", "Seat belt signs: OFF", C.SeatBelts, C.Off),
            Set("SD_BEACON", "SHUTDOWN", "Beacon: OFF", C.Beacon, 0),
            Set("SD_TAXILT", "SHUTDOWN", "Taxi lights: OFF", C.TaxiLights, 0),
            Reminder("SD_GROUND", "SHUTDOWN", "Doors and ground equipment as required — EFB Ground Equipment page"),
        }
    };

    private static Group BuildShutdownCL() => new()
    {
        Id = "SHUTDOWN_CL", Name = "Shutdown Checklist",
        Items = new()
        {
            Sensed("SDC_PARK", "SHUTDOWN_CL", "PARK BRAKE: ON", "PARK_BRAKE_ON"),
            Sensed("SDC_NOSESTEER", "SHUTDOWN_CL", "NOSE STEER: OFF", "NOSE_STEER_OFF"),
            Sensed("SDC_LENG", "SHUTDOWN_CL", "L ENG run: OFF", "L_ENG_RUN_ON", inverted: true),
            Reminder("SDC_APU_EXT", "SHUTDOWN_CL", "APU or EXT PWR: As required"),
            Sensed("SDC_RENG", "SHUTDOWN_CL", "R ENG run: OFF", "R_ENG_RUN_ON", inverted: true),
            Reminder("SDC_SLIDES", "SHUTDOWN_CL", "SLIDES disarmed: Checked"),
            Sensed("SDC_BELTS", "SHUTDOWN_CL", "SEAT BELTS: OFF", "SEAT_BELTS_OFF"),
            Sensed("SDC_BEACON", "SHUTDOWN_CL", "BEACON: OFF", "BEACON_LTS_ON", inverted: true),
        }
    };

    // ---------------------------------------------------------------- Power-off
    private static Group BuildPowerOff() => new()
    {
        Id = "SECURE", Name = "Power-off",
        Items = new()
        {
            Reminder("SC_ECL", "SECURE", "Electronic checklist on display unit 2"),
            Reminder("SC_COOLING", "SECURE", "Equipment cooling inlet: OFF — overhead, right outboard panel, in the cockpit"),
            Set("SC_EMER", "SECURE", "Emergency lights: OFF", C.EmerLights, C.Off),
            Parked(Set("SC_HYD3A", "SECURE", "Hydraulic pump 3A: OFF", C.Acmp3A, C.Off)),
            Parked(Set("SC_HYD3B", "SECURE", "Hydraulic pump 3B: OFF", C.Acmp3B, C.Off)),
            Parked(Set("SC_HYD2B", "SECURE", "Hydraulic pump 2B: OFF", C.Acmp2B, C.Off)),
            Ground(Set("SC_APU", "SECURE", "APU: OFF", C.ApuSwitch, C.ApuOff)),
            Set("SC_EXTPWR", "SECURE", "External power: OFF", C.ExtPower, 0),
            Set("SC_DOME", "SECURE", "Dome light: OFF", C.Dome, 0),
            BatteryOff(Set("SC_BATT1", "SECURE", "Battery 1: OFF", C.Battery1, 0)),
            BatteryOff(Set("SC_BATT2", "SECURE", "Battery 2: OFF", C.Battery2, 0)),
        }
    };

    private static Group BuildPowerOffCL() => new()
    {
        Id = "SECURE_CL", Name = "Power-off Checklist",
        Items = new()
        {
            Reminder("SCC_ECL", "SECURE_CL", "ECL: DU 2"),
            Reminder("SCC_COOLING", "SECURE_CL", "EQUIP COOLING, INLET: OFF"),   // INLET_OFF is mapped now, but the First Officer does not poll the inlet yet
            Sensed("SCC_EMER", "SECURE_CL", "EMER LTS: OFF", "EMER_LIGHTS_OFF"),
            Sensed("SCC_HYD3A", "SECURE_CL", "HYD 3A: OFF", "HYD_3A_OFF"),
            Sensed("SCC_HYD3B", "SECURE_CL", "HYD 3B: OFF", "HYD_3B_OFF"),
            Sensed("SCC_HYD2B", "SECURE_CL", "HYD 2B: OFF", "HYD_2B_OFF"),
            Sensed("SCC_APU", "SECURE_CL", "APU: OFF", "APU_OFF"),
            // Not sensed by the pack; "AVAIL" = connected but not in use, which is what the FO reads.
            Auto("SCC_EXTPWR", "SECURE_CL", "EXT PWR (if connected): AVAIL", C.ExtPower, v => v < 0.5, action: null),
            Sensed("SCC_DOME", "SECURE_CL", "DOME: OFF", "DOME_ON", inverted: true),
            Sensed("SCC_BATT1", "SECURE_CL", "BATT 1: OFF", "BATT_1_OFF"),
            Sensed("SCC_BATT2", "SECURE_CL", "BATT 2: OFF", "BATT_2_OFF"),
        }
    };

    // ---------------------------------------------------------------- builders

    private static bool Pos(double v, int position) => Math.Abs(v - position) < 0.5;

    /// <summary>An action line whose tick writes <paramref name="value"/> to <paramref name="key"/>
    /// and which auto-ticks while the control reads that value.</summary>
    private static Item Set(string id, string groupId, string label, string key, int value) =>
        Auto(id, groupId, label, key, v => Pos(v, value), (e, _) => e.Set(key, value));

    /// <summary>A three-position knob whose line accepts AUTO or ON and whose tick selects AUTO only
    /// from OFF (a knob the pilot set ON is never turned back to AUTO by a tick: the tick runs only
    /// when the line reads false, FO-12).</summary>
    private static Item AutoOrOnSet(string id, string groupId, string label, string key) =>
        Auto(id, groupId, label, key, v => v > 0.5, (e, _) => e.Set(key, C.Auto));

    /// <summary>A read-back line auto-detecting on the control the pack's sensed state maps to.</summary>
    private static Item Sensed(string id, string groupId, string label, string eclVariable, bool inverted = false)
    {
        var (key, value) = C.Sensed(eclVariable);
        return Auto(id, groupId, label, key, inverted ? v => !Pos(v, value) : v => Pos(v, value), action: null);
    }

    private static Item Auto(string id, string groupId, string label, string field, Func<double, bool> condition,
        string[]? additionalFields, CheckFn? action, Func<A220StateEvaluator, string?>? live = null) => new()
    {
        Id = id, GroupId = groupId, Label = label,
        Type = ChecklistItemType.AutoDetectable,
        AutoCompleteAllowed = true,
        ManualCompletionAllowed = true,
        StateFieldName = field,
        StateCondition = condition,
        RevertBehavior = RevertBehavior.RevertToState,
        AdditionalStateFields = additionalFields ?? Array.Empty<string>(),
        AdditionalStateCondition = condition,
        CheckAction = action,
        LiveValue = live,
    };

    private static Item Auto(string id, string groupId, string label, string field, Func<double, bool> condition,
        CheckFn? action, Func<A220StateEvaluator, string?>? live = null) =>
        Auto(id, groupId, label, field, condition, null, action, live);

    private static Item Reminder(string id, string groupId, string text,
        Func<A220StateEvaluator, string?>? live = null) => new()
    {
        Id = id, GroupId = groupId, Label = text,
        Type = ChecklistItemType.CaptainReminder,
        ManualCompletionAllowed = true,
        ReminderText = text,
        LiveValue = live,
    };

    private static Item LeaveAlone(Item item, Func<A220StateEvaluator, bool> when, string text)
    {
        item.LeaveAloneWhen = when;
        item.LeaveAloneText = text;
        return item;
    }

    internal const string NotOnGroundText = "Not on the ground, so this is left as it is.";
    internal const string EnginesStayText =
        "Engine left running: not on the ground, or no APU generator or external power to take the buses.";
    internal const string NotParkedText = "Left on: not on the ground with both engines stopped.";
    internal const string ColdOnlyText = "Left as it is: not on the ground, or the engines are not reading stopped.";

    /// <summary>Only on the ground (flaps, the APU).</summary>
    private static Item Ground(Item item) => LeaveAlone(item, s => !s.OnTheGround, NotOnGroundText);

    /// <summary>A run switch OFF in Power-on: only on the ground with both engines reading stopped
    /// (FO-25): airborne with both engines out, a run switch off ends a relight.</summary>
    private static Item EngineOff(Item item) =>
        LeaveAlone(item, s => !s.OnTheGround || !s.IsOn(S.EnginesOff), ColdOnlyText);

    /// <summary>A run switch OFF at Shutdown: on the ground with a power source on line (FO-25).</summary>
    private static Item EngineCut(Item item) =>
        LeaveAlone(item, s => !s.OnTheGround || !s.IsOn(S.PowerSource), EnginesStayText);

    internal const string BatteryStaysText =
        "Battery left on: not on the ground with both engines stopped, or the APU has not read stopped with its door closed yet.";

    /// <summary>A battery OFF: parked, AND the APU read stopped with its door closed: the same
    /// condition the Power-off flow waits for (SC_APU_WAIT) before its battery steps.</summary>
    private static Item BatteryOff(Item item) =>
        LeaveAlone(item, s => !s.OnTheGround || !s.IsOn(S.EnginesOff) || !s.IsOn(S.ApuShutDown), BatteryStaysText);

    /// <summary>Hydraulics OFF: on the ground with both engines stopped (FO-25).</summary>
    private static Item Parked(Item item) =>
        LeaveAlone(item, s => !s.OnTheGround || !s.IsOn(S.EnginesOff), NotParkedText);
}
