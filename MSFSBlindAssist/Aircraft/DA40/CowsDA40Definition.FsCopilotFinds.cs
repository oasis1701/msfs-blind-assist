using System.Collections.Generic;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Readouts the aeroplane computes and shows but has no control for, taken from FS Copilot's
/// COWS_DA40NG.yaml. FS Copilot syncs a shared cockpit, so its file is an independent
/// inventory of the airframe's state, which the interaction-surface audit (clickable
/// components only) cannot give (DA40-17). The values measured for each are in docs/da40.md.
///
/// A variable named in a third-party file is a claim: read it live, or find it in the
/// package, before defining it.
///
/// AFCS_POWER is on bus.2 (BUS_AVN in systems.cfg), so it reads 0 with the avionics master
/// off. That is not a fault: it answers "is the autopilot powered at all".
///
/// Units are declared "number" and the spoken unit comes from TryGetFsCopilotDisplayOverride:
/// every one of these is an L:var, and an L:var registered with a converting unit makes
/// SimConnect convert from its own base unit and return garbage (DA40S-3).
///
/// ELEC_BATT_ECU_CAPACITY is spoken without a unit. It measured 145.95, so it is not a
/// percentage, and nothing in the package names its unit.
/// </summary>
public partial class CowsDA40Definition
{
    private static void AddFsCopilotReadout(Dictionary<string, SimVarDefinition> v, string key,
        string lvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = lvar,
            DisplayName = display,
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F1"
        };
    }

    private static Dictionary<string, SimVarDefinition> BuildFsCopilotFindVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // The G1000's minimums. A blind pilot flying an approach has no other way to read
        // back the DA or MDA they set on the PFD, and 0 genuinely means "not set" - which
        // is a different answer from "I cannot tell you".
        AddFsCopilotReadout(v, "DA40_G1000_MINIMUMS", "COWS_MINIMUMS_ALTITUDE",
            "Minimums Altitude");

        // The MFD fuel calculator. ⚠️ NOT the tanks - it is a TOTALISER the pilot sets and
        // which counts down by fuel USED, so it can disagree with the tank gauges by design
        // (measured: tanks 37.2 gal against a calculator showing 32.2 remaining). Both
        // numbers are true and they answer different questions.
        AddFsCopilotReadout(v, "DA40_FUEL_TOTALISER_REM", "FUEL_TOTALISER_REM",
            "Fuel Calculator Remaining");
        AddFsCopilotReadout(v, "DA40_FUEL_TOTALISER_USED", "FUEL_TOTALISER_USE",
            "Fuel Calculator Used");

        // ⚠️ Never read the fuel temperatures from FUEL_TEMP_C:1/:2: they are the physics
        // behind the DISP_FT:1/:2 indications this definition reads (DA40E-9). With
        // FAILURES_DISP_FUEL_T:1 set, DISP_FT:1 went from 36.73 to -63.26 while FUEL_TEMP_C:1
        // stayed at 36.81, a healthy temperature off a dead gauge.
        //
        // Never test for a failed indication by comparing against 0: oil temperature and volts
        // go to 0, fuel temperature goes off-scale negative.

        // Whether the pitot heat is actually working. The switch position and the CAS message
        // both say what was commanded; this is the only thing that says the element is
        // warming. It sits near ambient when off.
        AddFsCopilotReadout(v, "DA40_PITOT_TEMP", "PITOT_TEMP",
            "Pitot Temperature");

        // The ECU's own backup battery - what keeps the FADEC alive if the main bus dies.
        // Unit deliberately unnamed; see the class comment.
        AddFsCopilotReadout(v, "DA40_ELEC_BATT_ECU_CAPACITY", "ELEC_BATT_ECU_CAPACITY",
            "ECU Battery Capacity");
        // DA40_ELEC_BATT_SURF (the battery's surface charge, ELEC_BATT_SURF_VOLT) is defined in
        // CowsDA40Definition.Cows120.

        // Is the autopilot POWERED - a different question from whether it is engaged. It
        // lives on the avionics bus.
        AddFsCopilotReadout(v, "DA40_AP_POWERED", "AFCS_POWER",
            "Autopilot Powered");

        return v;
    }

    /// <summary>
    /// The unit a pilot HEARS. See the class comment for why it cannot come from Units.
    /// </summary>
    private bool TryGetFsCopilotDisplayOverride(string varKey, double value, out string text)
    {
        // The ECU test button RAMPS - about 0.67 while held, never exactly 1 - so the
        // reading is whether it is down, not the ramp's current value.
        if (varKey == "DA40_ECU_TEST_HELD")
        {
            text = value > 0.25 ? "Held" : "Not held";
            return true;
        }

        switch (varKey)
        {
            case "DA40_G1000_MINIMUMS":
                text = value <= 0 ? "Not set" : $"{value:0} feet";
                return true;

            case "DA40_FUEL_TOTALISER_REM":
            case "DA40_FUEL_TOTALISER_USED":
                text = FormattableString.Invariant($"{value:0.0} gallons");
                return true;

            case "DA40_PITOT_TEMP":
                text = $"{value:0} degrees C";
                return true;

            case "DA40_AP_POWERED":
                // A bool dressed as a number by the model. Named as a state, not a figure.
                text = value > 0.5 ? "Powered" : "Not powered";
                return true;
        }

        text = "";
        return false;
    }

    /// <summary>Where each find is read. Appended to the panels they belong to.</summary>
    private static readonly List<string> FsCopilotFuelRows = new()
    {
        "DA40_FUEL_TOTALISER_REM", "DA40_FUEL_TOTALISER_USED"
    };

    private static readonly List<string> FsCopilotElectricalRows = new()
    {
        "DA40_ELEC_BATT_ECU_CAPACITY", "DA40_ELEC_BATT_SURF"
    };

    private static readonly List<string> FsCopilotIcePitotRows = new() { "DA40_PITOT_TEMP" };

    private static readonly List<string> FsCopilotAutopilotRows = new()
    {
        "DA40_AP_POWERED", "DA40_G1000_MINIMUMS"
    };

    // ==================================================================================
    // Everything else the YAML names that the aeroplane really has.
    //
    // ⚠️ Check every name against the package before defining it. The YAML lists names the
    // aircraft does not contain (LIGHTING_PANEL_1 / LIGHTING_GLARESHIELD_1; the real
    // brightness inputs are LIGHT POTENTIOMETER), and a missing L:var reads 0 forever, so the
    // row would report "no failure" about a system nothing is watching.
    //
    // The answer changes with the COWS version, so re-scan on every update. As of 1.2.0
    // FAILURES_SENS_* is the indication-failure input (DA40-2), and AFCS_FAIL_AIL/ELE/TRIM are
    // the servo-failure flags behind the PFD's ROLL, PTCH and PTRM warnings, which the CAS
    // reader announces.
    // ==================================================================================

    private static void AddFind(Dictionary<string, SimVarDefinition> v, string key, string name,
        SimVarType type, string display, string units = "number",
        string format = "F1", Dictionary<double, string>? states = null, bool announce = false)
    {
        var d = new SimVarDefinition
        {
            Name = name,
            DisplayName = display,
            Type = type,
            Units = units,
            UpdateFrequency = announce ? UpdateFrequency.Continuous : UpdateFrequency.OnRequest,
            IsAnnounced = announce,
            Format = format
        };
        if (states != null) d.ValueDescriptions = states;
        else { d.RenderAsReadOnlyStatus = true; d.ExcludeFromMonitorManager = true; }
        v[key] = d;
    }

    private static Dictionary<string, SimVarDefinition> BuildFsCopilotSecondPassVariables(bool isNg)
    {
        var v = new Dictionary<string, SimVarDefinition>();
        var yesNo = new Dictionary<double, string> { [0] = "No", [1] = "Yes" };

        // ---------- The two that must interrupt: engine fire and engine failure ----------
        //
        // ⚠️ The NG's fire is never on the stock SimVar. Its logic catches ENG ON FIRE:1 the
        // moment anything raises it, clears it, and carries the fire on L:FIRE_ENG:1 (which
        // spreads damage on a timer, and goes out below 500 rpm or with the fuel valve OFF),
        // so the stock SimVar reads 0 through the whole fire. The XLS burns on the stock SimVar.
        if (isNg)
            AddFind(v, "DA40_ENG_FIRE", "FIRE_ENG:1", SimVarType.LVar, "Engine Fire",
                "number", "F0", new Dictionary<double, string> { [0] = "No", [1] = "FIRE" }, true);
        else
            AddFind(v, "DA40_ENG_FIRE", "ENG ON FIRE:1", SimVarType.SimVar, "Engine Fire",
                "bool", "F0", new Dictionary<double, string> { [0] = "No", [1] = "FIRE" }, true);

        AddFind(v, "DA40_ENG_FAILED", "GENERAL ENG FAILED:1", SimVarType.SimVar,
            "Engine Failed",
            "bool", "F0", yesNo, true);

        // ---------- ENGINE THERMAL, AT FULL RESOLUTION ----------
        //
        // WARNING: WC_TEMP_BLOCK IS THE ONE WITH A LIMIT ATTACHED. The model damages the
        // block directly above 140 C, with no failure involved and regardless of the damage
        // switch - so it is the temperature that can wreck the engine while every gauge a
        // pilot can read stays green. Measured 84.99 C on the ground.
        AddFind(v, "DA40_ENG_BLOCK_TEMP", "WC_TEMP_BLOCK:1", SimVarType.LVar,
            "Block Temperature");
        AddFind(v, "DA40_ENG_RAD_TEMP", "WC_TEMP_RAD:1", SimVarType.LVar,
            "Radiator Temperature");
        AddFind(v, "DA40_ENG_THERMOSTAT", "WC_THERMOSTAT:1", SimVarType.LVar,
            "Thermostat");

        // The coolant, both halves: how much is left and how fast it is going.
        AddFind(v, "DA40_ENG_COOLANT_LEVEL", "RECIP ENG COOLANT RESERVOIR PERCENT:1",
            SimVarType.SimVar, "Coolant Reservoir",
            "percent", "F0");
        AddFind(v, "DA40_ENG_COOLANT_LEAK_RATE", "ENG_COOLANT_LEAK:1", SimVarType.LVar,
            "Coolant Leak");

        // ---------- DAMAGE THE HEALTH FIGURES DO NOT COVER ----------
        //
        // WARNING: These are SEPARATE accumulators, not components of HEALTH_*. Turbo
        // friction and fuel oscillation each track their own wear, so an engine can be
        // accumulating damage that every health percentage still reports as fine.
        AddFind(v, "DA40_DAMAGE_TURBO_FRICTION", "DAMAGE_TURBO_FRIC:1", SimVarType.LVar,
            "Turbo Friction Damage");
        AddFind(v, "DA40_DAMAGE_FUEL_OSCILLATION", "DAMAGE_FUEL_OSCI:1", SimVarType.LVar,
            "Fuel Oscillation Damage");

        // ---------- THE ECUs, BEYOND PASS/FAIL ----------
        AddFind(v, "DA40_ECU_A_STARTING", "FADEC_START_ECU_A:1", SimVarType.LVar,
            "ECU A Starting", "number", "F0", yesNo);
        AddFind(v, "DA40_ECU_B_STARTING", "FADEC_START_ECU_B:1", SimVarType.LVar,
            "ECU B Starting", "number", "F0", yesNo);
        AddFind(v, "DA40_ECU_A_FAIL_TIME", "FADEC_ECU_FAIL_TIME_A:1", SimVarType.LVar,
            "ECU A Fault Timer");
        AddFind(v, "DA40_ECU_B_FAIL_TIME", "FADEC_ECU_FAIL_TIME_B:1", SimVarType.LVar,
            "ECU B Fault Timer");

        // ---------- WHAT THE AUTOPILOT SERVOS ARE PULLING AGAINST ----------
        //
        // The one honest answer to "is the autopilot fighting me". A servo working hard is
        // how an out-of-trim aeroplane shows itself before the autopilot gives up.
        AddFind(v, "DA40_AP_FORCE_AILERON", "AFCS_FORCE_AIL", SimVarType.LVar,
            "Aileron Servo Force");
        AddFind(v, "DA40_AP_FORCE_ELEVATOR", "AFCS_FORCE_ELE", SimVarType.LVar,
            "Elevator Servo Force");

        // ---------- TO/GA's READ-BACK ----------
        //
        // The state behind the go-around button when the FMA cannot be read, and what tells the
        // press check the press was taken. Delivered but never spoken: the FMA says "GA"
        // (ApModeIsSpokenByFma), so it has no Monitor Manager row either.
        AddFind(v, "DA40_AP_TOGA_ACTIVE", "WT_TOGA_ACTIVE", SimVarType.LVar,
            "Go Around Mode", "number", "F0",
            new Dictionary<double, string> { [0] = "Off", [1] = "Active" }, true);
        v["DA40_AP_TOGA_ACTIVE"].ExcludeFromMonitorManager = true;

        // ---------- THE START, WHILE IT IS HAPPENING ----------
        AddFind(v, "DA40_START_AUTOSTART_STEP", "AUTOSTART_STEP", SimVarType.LVar,
            "Auto Start Step",
            "number", "F0");
        AddFind(v, "DA40_START_INPUT", "INPUT_START", SimVarType.LVar,
            "Start Input", "percent", "F0");

        // ---------- Failures: fuel, left and right, and the wastegates ----------
        AddFind(v, "DA40_FAIL_FUEL_LEFT", "FAILURES_FUEL_L", SimVarType.LVar,
            "Left Fuel Failure", "number", "F0", yesNo, true);
        AddFind(v, "DA40_FAIL_FUEL_RIGHT", "FAILURES_FUEL_R", SimVarType.LVar,
            "Right Fuel Failure", "number", "F0", yesNo, true);
        AddFind(v, "DA40_FAIL_WASTEGATE_A", "FAILURES_WASTEGATE_A:1", SimVarType.LVar,
            "Wastegate A Failure", "number", "F0", yesNo, true);
        AddFind(v, "DA40_FAIL_WASTEGATE_B", "FAILURES_WASTEGATE_B:1", SimVarType.LVar,
            "Wastegate B Failure", "number", "F0", yesNo, true);

        return v;
    }

    /// <summary>The rows of the variables above, by the panel each belongs to.</summary>
    private static readonly List<string> FsCopilotEngineRows = new()
    {
        "DA40_ENG_FIRE", "DA40_ENG_FAILED",
        // No gauge exists for these three, so there is no indication to read around, as with
        // engine damage and health.
        "DA40_ENG_BLOCK_TEMP", "DA40_ENG_RAD_TEMP", "DA40_ENG_THERMOSTAT",
        "DA40_ENG_COOLANT_LEVEL", "DA40_ENG_COOLANT_LEAK_RATE"
    };

    private static readonly List<string> FsCopilotEcuRows = new()
    {
        "DA40_ECU_A_STARTING", "DA40_ECU_B_STARTING",
        "DA40_ECU_A_FAIL_TIME", "DA40_ECU_B_FAIL_TIME"
    };

    private static readonly List<string> FsCopilotApRows2 = new()
    {
        "DA40_AP_FORCE_AILERON", "DA40_AP_FORCE_ELEVATOR", "DA40_AP_TOGA_ACTIVE"
    };

    private static readonly List<string> FsCopilotStartRows = new()
    {
        "DA40_START_AUTOSTART_STEP", "DA40_START_INPUT"
    };

    private static readonly List<string> FsCopilotDamageRows = new()
    {
        "DA40_DAMAGE_TURBO_FRICTION", "DA40_DAMAGE_FUEL_OSCILLATION"
    };

    private static readonly List<string> FsCopilotFuelFailureRows = new()
    {
        "DA40_FAIL_FUEL_LEFT", "DA40_FAIL_FUEL_RIGHT"
    };

    private static readonly List<string> FsCopilotEngineFailureRows = new()
    {
        "DA40_FAIL_WASTEGATE_A", "DA40_FAIL_WASTEGATE_B"
    };

    // ==================================================================================
    // Damage accumulators, the turbocharger failure, held inputs and the stock switch mirrors.
    //
    // ⚠️ DISP_* is the INDICATION and fails with it (DA40E-9): FAILURES_DISP_OT = 1 took
    // DISP_OT from 87.59 to 0 while WC_TEMP_OIL_SENS still read 86.70. So, here and on any
    // other COWS airframe:
    //   - a quantity WITH an indication is read from DISP_*, never from WC_TEMP_* and the
    //     like: when the gauge fails the pilot loses it, as a sighted pilot does;
    //   - a quantity with NO indication (block and radiator temperature, the thermostat,
    //     damage and health) may be read from the model.
    //
    // DISP_* also lags (87.59 drawn against 86.70 computed on a cooling engine). That is the
    // gauge's own needle, not a fault.
    //
    // The NG's RPM is the exception: it reads PROP_RPM_SENS:1, because FAILURES_DISP_RPM does
    // not exist on the NG. The XLS has that failure, so its RPM reads DISP_PROP_RPM.
    // ==================================================================================

    private static Dictionary<string, SimVarDefinition> BuildFsCopilotThirdPassVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        var yesNo = new Dictionary<double, string> { [0] = "No", [1] = "Yes" };

        // ---------- THE RAW DAMAGE ACCUMULATORS ----------
        //
        // WARNING: NOT THE SAME SCALE AS EACH OTHER. The model computes
        // HEALTH_BLOCK = 1 - DAMAGE_BLOCK/800 but HEALTH_OIL = (100 - DAMAGE_OIL)/100, so a
        // completely destroyed block publishes 0.875 health. The health percentages are
        // rescaled for the pilot; these are what the model actually counts.
        AddFind(v, "DA40_DAMAGE_BLOCK_RAW", "DAMAGE_BLOCK:1", SimVarType.LVar,
            "Block Damage");
        AddFind(v, "DA40_DAMAGE_OIL_RAW", "DAMAGE_OIL:1", SimVarType.LVar,
            "Oil Damage");
        AddFind(v, "DA40_DAMAGE_TURBO_RAW", "DAMAGE_TURBO:1", SimVarType.LVar,
            "Turbocharger Damage");
        AddFind(v, "DA40_DAMAGE_FUEL_RAW", "DAMAGE_FUEL:1", SimVarType.LVar,
            "Fuel System Damage");
        AddFind(v, "DA40_DAMAGE_FUEL_PUMP_1", "DAMAGE_FUEL:11", SimVarType.LVar,
            "Fuel Pump 1 Damage");
        AddFind(v, "DA40_DAMAGE_FUEL_PUMP_2", "DAMAGE_FUEL:12", SimVarType.LVar,
            "Fuel Pump 2 Damage");

        // ---------- The turbocharger failure ----------
        // (FAILURES_PROP:1 is a settable failure with three modes, so it is a row of its own
        // in the Engine Failures controls — CowsDA40Definition.Failures.)
        AddFind(v, "DA40_FAIL_TURBO_STOCK", "RECIP ENG TURBOCHARGER FAILED:1",
            SimVarType.SimVar, "Turbocharger Failed",
            "bool", "F0", yesNo, true);

        // ---------- WHAT THE PILOT IS HOLDING ----------
        AddFind(v, "DA40_TRIM_AXIS_INPUT", "INPUT_TRIM_AXIS", SimVarType.LVar,
            "Trim Axis Input");
        // ⚠️ Never bind FS Copilot's "ECU_TEST:1_IsDown" (or any _IsDown name): the package
        // has none, and a missing L:var reads 0, so the row would say "No" with the button
        // held. The real variable is ECU_TEST:1, which the model declares
        // ASOBO_GT_Push_Button_Held and ramps: it reads about 0.67 while held and never
        // exactly 1, hence a threshold rather than a yes/no on the raw value.
        AddFind(v, "DA40_ECU_TEST_HELD", "ECU_TEST:1", SimVarType.LVar,
            "ECU Test Button Held",
            "number", "F2");

        // ---------- THE STOCK SWITCH MIRRORS ----------
        //
        // Bound as the STOCK variables the sim itself keeps, beside the model's own inputs.
        // They are what an external tool sees, and a disagreement between the two is exactly
        // the kind of fault that is otherwise invisible.
        // A switch reads Off or On, never No or Yes: that wording belongs to the fault flags
        // ("Trim Runaway: No"), which are questions.
        var offOn = new Dictionary<double, string> { [0] = "Off", [1] = "On" };

        AddFind(v, "DA40_PITOT_HEAT_STOCK", "PITOT HEAT SWITCH:1", SimVarType.SimVar,
            "Pitot Heat Switch", "bool", "F0", offOn);
        // Not the engine master, whose row is RECIP ENG ENGINE MASTER SWITCH:1 (EngineStart,
        // DA40E-15): this is the alternator the model connects behind it while the ECU bus is
        // above 17 V. Off with the master on is the ALTN FAIL the CAS reports, and the bus dip
        // of every start.
        AddFind(v, "DA40_ALTERNATOR_STOCK", "GENERAL ENG MASTER ALTERNATOR:1",
            SimVarType.SimVar, "Alternator",
            "bool", "F0", offOn);
        AddFind(v, "DA40_FUEL_PUMP_STOCK", "GENERAL ENG FUEL PUMP SWITCH EX1:1",
            SimVarType.SimVar, "Fuel Pump Switch",
            "bool", "F0", offOn);

        return v;
    }

    // ⚠️ Never add the YAML's reset buttons here: the definition already has all six the MFD's
    // Reset Menu offers (DA40_FAIL_RESET, _DAMAGE, _BATT, _ECU, _WIRE, _ALL). A button's Name
    // is its own key and the L:var it writes lives in the setter, so before calling an L:var
    // missing, search the source for it as well as the definitions' Names (DA40-17).

    private static readonly List<string> FsCopilotEngineRows2 = new()
    {
        // Switch mirrors only: never a temperature that has a gauge of its own (DA40E-9).
        "DA40_ALTERNATOR_STOCK", "DA40_FUEL_PUMP_STOCK"
    };

    private static readonly List<string> FsCopilotDamageRows2 = new()
    {
        "DA40_DAMAGE_BLOCK_RAW", "DA40_DAMAGE_OIL_RAW", "DA40_DAMAGE_TURBO_RAW",
        "DA40_DAMAGE_FUEL_RAW", "DA40_DAMAGE_FUEL_PUMP_1", "DA40_DAMAGE_FUEL_PUMP_2"
    };


    private static readonly List<string> FsCopilotTrimRows = new() { "DA40_TRIM_AXIS_INPUT" };
    private static readonly List<string> FsCopilotEcuRows2 = new() { "DA40_ECU_TEST_HELD" };
    private static readonly List<string> FsCopilotIcePitotRows2 = new() { "DA40_PITOT_HEAT_STOCK" };
    private static readonly List<string> FsCopilotEngineFailureRows2 = new()
    {
        "DA40_FAIL_TURBO_STOCK"
    };
}
