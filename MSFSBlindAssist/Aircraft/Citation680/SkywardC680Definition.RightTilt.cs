using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The variables of Pressurization and Bleed, the temperatures and baggage heat, Hydraulics, Fuel, oxygen, the CVR and
/// the ELT (built here as they were on the first panel tree; each control's panel is in the .Panels.cs partial). Every selector's position words are the model's own (checked live where the
/// order was not obvious — see docs/citation680-variables.md).
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildRightTiltVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---- Pressurization and Bleed
        AddSelector(v, "C680_PRESS_SRC", "SW_SOV_PRESS_SRC", "PRESS SOURCE Knob", new[] { "EMER", "L", "NORM", "R", "OFF" });
        AddSelector(v, "C680_BLEED_L", "SW_SOV_L_BLEED_AIR", "Left BLEED AIR Knob", new[] { "OFF", "LP", "NORM", "HP" });
        AddSelector(v, "C680_BLEED_R", "SW_SOV_R_BLEED_AIR", "Right BLEED AIR Knob", new[] { "OFF", "LP", "NORM", "HP" });
        AddSwitch(v, "C680_PRESS_MODE", "SW_SOV_PRESS_MODE", "PRESS MODE", "Auto", "Manual");
        AddSelector(v, "C680_CABIN_ALT_SW", "SW_SOV_CABIN_ALT_SWITCH_POS", "CABIN ALT Switch", new[] { "Center" });
        v["C680_CABIN_ALT_SW"].ValueDescriptions = new Dictionary<double, string> { [-1] = "Down", [0] = "Center", [1] = "Up" }; // the model stores -1/0/1
        AddSwitch(v, "C680_PRESS_DUMP_COVER", C680SwitchMirror.DumpCover, "DUMP Cover", "Closed", "Open");
        AddSimSwitch(v, "C680_PRESS_DUMP", "PRESSURIZATION DUMP SWITCH", "DUMP", "Normal", "Dump");
        AddKnob(v, "C680_PRESS_RATE", "SW_SOV_PRESSURIZATION_RATE", "Pressurization Rate Knob");
        AddReadout(v, "C680_CABIN_ALT", "SW_SOV_CABIN_ALT", "Cabin Altitude", "number", "F0");
        AddSimReadout(v, "C680_CABIN_RATE", "PRESSURIZATION CABIN ALTITUDE RATE", "Cabin Rate", "feet per minute", "F0");
        AddSimReadout(v, "C680_CABIN_DIFF", "PRESSURIZATION PRESSURE DIFFERENTIAL", "Cabin Differential", "psi", "F1");
        // Derived: neither simulator knows PRESSURIZATION LANDING ELEVATION for this aircraft (NAME_UNRECOGNIZED, 2020
        // measured 2026-12-16, 2024 2026-12-23); the vendor keeps it in its avionics settings (TryLandingElevationDisplay).
        AddDerived(v, LandingElevationKey, "Landing Elevation (set on the MFD touchscreen)");
        AddFlag(v, "C680_PRESS_EMER", "SW_SOV_BLEED_EMER_ACTIVE", "Emergency Pressurization", "Off", "Active");
        AddFlag(v, "C680_DUCT_CKPT", "SW_SOV_BLEED_COCKPIT_DUCT_ACTIVE", "Cockpit Duct", "Closed", "Flowing");
        AddFlag(v, "C680_DUCT_CABIN", "SW_SOV_BLEED_CABIN_DUCT_ACTIVE", "Cabin Duct", "Closed", "Flowing");
        AddFlag(v, "C680_BLEED_ENG_L", "BLEED AIR ENGINE:1", "Left Engine Bleed", "Off", "On", simvar: true);
        AddFlag(v, "C680_BLEED_ENG_R", "BLEED AIR ENGINE:2", "Right Engine Bleed", "Off", "On", simvar: true);
        AddFlag(v, "C680_ECS_ACTIVE", "SW_SOV_ECS_ACTIVE", "Environmental Control", "Off", "Active");

        // ---- Cabin Environment (B:SOV_ECS_n_Temp_Inc/Dec drive the two temperature selectors)
        AddReadout(v, "C680_CKPT_TMP_SEL", "SW_SOV_CKPT_TMP_SEL", "Cockpit Temperature Select", "number", "F0");
        AddReadout(v, "C680_CABIN_TMP_SEL", "SW_SOV_CABIN_TMP_SEL", "Cabin Temperature Select", "number", "F0");
        AddSwitch(v, "C680_BAG_HEAT", "SW_SOV_BLEED_BAGHEAT_MODE", "BAG HEAT");
        AddReadout(v, "C680_CKPT_TMP", "SW_SOV_CKPT_TMP_CUR", "Cockpit Temperature", "number", "F0");
        AddReadout(v, "C680_CABIN_TMP", "SW_SOV_CABIN_TMP_CUR", "Cabin Temperature", "number", "F0");
        AddReadout(v, "C680_CKPT_FAN", "SW_SOV_Cockpit_Fan_1_Speed", "Cockpit Fan Speed", "number", "F0");
        AddReadout(v, "C680_AVN_FAN", "SW_SOV_Avionics_Fan_1_Speed", "Avionics Fan Speed", "number", "F0");

        // ---- Hydraulics (AUX PUMP is an electrical circuit, a different one in each simulator:
        // C680ElectricalSources.AuxHydPumpCircuit; C680SwitchMirror copies the running sim's into the L:var)
        AddSwitch(v, "C680_HYD_AUX", C680SwitchMirror.AuxHydPump, "AUX HYD PUMP");
        // The engine-driven pumps' switches: ON (0, the pump pressurising, the plugin's default) and UNLOAD (1), the
        // plugin's own enum (SovereignMfdPlugins.js); switch 1 feeds its left-engine input, switch 2 its right.
        AddSwitch(v, "C680_HYD_SW_1_COVER", "HYDRAULICS_Switch_1_Cover", LeftHydPump + CoverSuffix, "Closed", "Open");
        AddSwitch(v, "C680_HYD_SW_1", "SW_SOV_HYDRAULICS_Switch_1", LeftHydPump, "ON", "UNLOAD");
        AddSwitch(v, "C680_HYD_SW_2_COVER", "HYDRAULICS_Switch_2_Cover", RightHydPump + CoverSuffix, "Closed", "Open");
        AddSwitch(v, "C680_HYD_SW_2", "SW_SOV_HYDRAULICS_Switch_2", RightHydPump, "ON", "UNLOAD");
        AddReadout(v, "C680_HYD_PSI", "SW_SOV_HYD_PRESSURE", "Hydraulic Pressure", "number", "F0");
        AddReadout(v, "C680_HYD_QTY", "SW_SOV_HYD_RESERVOIR", "Hydraulic Reservoir", "number", "F0");
        AddFlag(v, "C680_HYD_PUMP_L", "SW_SOV_HYD_ENG1_PUMP", "Left Engine Pump", "Off", "On");
        AddFlag(v, "C680_HYD_PUMP_R", "SW_SOV_HYD_ENG2_PUMP", "Right Engine Pump", "Off", "On");
        AddFlag(v, "C680_HYD_AUX_ON", "SW_SOV_HYD_AUX_PUMP", "Aux Pump", "Off", "On");

        // ---- Fuel (checklist: BOOST PUMP, CROSSFEED)
        // Out (0) the pump runs only when the plugin commands it, the checklist's NORM; in (1) it is selected ON.
        AddSwitch(v, "C680_BOOST_L", "SW_SOV_FUEL_PUMP_1_ON_SWITCH", "Left BOOST PUMP", "NORM", "ON");
        AddSwitch(v, "C680_BOOST_R", "SW_SOV_FUEL_PUMP_2_ON_SWITCH", "Right BOOST PUMP", "NORM", "ON");
        AddSelector(v, "C680_CROSSFEED", "SW_SOV_FUEL_TRANSFER", "CROSSFEED Knob", new[] { "Left Tank", "Off", "Right Tank" });
        AddSimReadout(v, "C680_FUEL_L_LB", "FUELSYSTEM TANK WEIGHT:1", "Left Tank", "pounds", "F0");
        AddSimReadout(v, "C680_FUEL_R_LB", "FUELSYSTEM TANK WEIGHT:2", "Right Tank", "pounds", "F0");
        AddSimReadout(v, "C680_FUEL_TOTAL_LB", "FUEL TOTAL QUANTITY WEIGHT", "Total Fuel", "pounds", "F0");
        AddStateReadout(v, "C680_FUEL_LOW", "SW_SOV_FUEL_LEVEL_LOW", "Fuel Level Low",
            new Dictionary<double, string> { [0] = "No", [1] = "Left", [2] = "Right", [3] = "Both" });
        AddFlag(v, "C680_FUEL_IMBAL", "SW_SOV_FUEL_IMBALANCE_ACTIVE", "Fuel Imbalance", "No", "Yes");
        AddFlag(v, "C680_BOOST_L_ON", "FUELSYSTEM PUMP ACTIVE:1", "Left Boost Pump", "Off", "Running", simvar: true);
        AddFlag(v, "C680_BOOST_R_ON", "FUELSYSTEM PUMP ACTIVE:2", "Right Boost Pump", "Off", "Running", simvar: true);
        AddSimReadout(v, "C680_FUEL_USED_L", "GENERAL ENG FUEL USED SINCE START:1", "Left Fuel Used", "pounds", "F0");
        AddSimReadout(v, "C680_FUEL_USED_R", "GENERAL ENG FUEL USED SINCE START:2", "Right Fuel Used", "pounds", "F0");

        // ---- Oxygen and Emergency (PASS OXY knob = Mask_Selector_Position, checklist wording)
        // The model's NORM drops the masks by itself above a 14,500 ft cabin (SOV_Logic.xml Masks_Automatic_Deployement):
        // the checklist's AUTO, so both words.
        AddSelector(v, "C680_PASS_OXY", "Mask_Selector_Position", "PASS OXY Knob", new[] { "OFF", "AUTO (NORM)", "ON" });
        AddSwitch(v, "C680_MASK_L", "Mask_Oxygen_L", "Left Crew Mask", "Stowed", "Donned");
        AddSwitch(v, "C680_MASK_R", "Mask_Oxygen_R", "Right Crew Mask", "Stowed", "Donned");
        AddButton(v, "C680_OXY_TEST_L", "Left Oxygen Test");
        AddButton(v, "C680_OXY_TEST_R", "Right Oxygen Test");
        AddSwitch(v, "C680_OXY_TWO", "SW_SOV_OXYGEN_TWO_BOTTLES", "Second Oxygen Bottle", "Not installed", "Installed");
        AddReadout(v, "C680_OXY_L_PSI", "Oxygen_Tank_L_Gauge", "Left Oxygen Pressure", "psi", "F0");
        AddReadout(v, "C680_OXY_R_PSI", "Oxygen_Tank_R_Gauge", "Right Oxygen Pressure", "psi", "F0");
        // The PASSENGER oxygen, which only the PASS OXY knob writes (SOV_Logic.xml Oxygen_Mask_Selector, 1246-1261): L:Oxy_Flow
        // is 1 at NORM and L:Oxy_Flow_Force 1 at ON. NORM flows (drains the bottles) only above a 14,500 ft cabin, ON always
        // (Masks_Automatic_Deployement, 1270-1297). The crew masks and the OXY TEST buttons never write either; a donned
        // mask drains its bottle on its own (Masks_Manual_Deployement). The row says the flow in those words
        // (PassengerOxygenWords), spoken once it settles after a knob turn ([C680-45]).
        AddReadout(v, "C680_OXY_FLOW", "Oxy_Flow", "Passenger Oxygen Flow", "number", "F0");
        Settle(v, "C680_OXY_FLOW");
        AddReadout(v, "C680_OXY_FLOW_FORCE", "Oxy_Flow_Force", "Passenger Oxygen Forced", "number", "F0");
        Cache(v, "C680_OXY_FLOW_FORCE");
        // The headset clickspot is a switch in the model (ASOBO_GT_Switch_Code, a two-position toggle), not a push: a combo.
        AddSwitch(v, "C680_CVR_HEADSET", "SW_SOV_CVR_headset_button", "CVR Headset");
        AddButton(v, "C680_CVR_TEST", CvrTest + HeldButtonSuffix);
        AddButton(v, "C680_CVR_ERASE", CvrErase + HeldButtonSuffix);
        // Lit once the test button has been held more than 3 s (the vendor's CVR logic); it speaks as it changes.
        AddLamp(v, "C680_CVR_IND", "CVR_indicator", CvrTest + " Light", "Out", "Lit");
        SpeaksOwnResult(v, "C680_CVR_TEST");    // "CVR Test done" (Hold)
        SpeaksOwnResult(v, "C680_CVR_ERASE");
        AddSimSwitch(v, "C680_ELT", "ELT ACTIVATED", "ELT Switch", "Armed", "On");

        // Both oxygen gauges ride the batch: only the batch reads an L:var in its units (psi). An on-request L:var is
        // always read as "number", the vendor's stored pascals (the right gauge read 12390461 for 1797 psi, 2026-12-06).
        foreach (var k in new[] { "C680_FUEL_L_LB", "C680_FUEL_R_LB", "C680_FUEL_TOTAL_LB", "C680_CABIN_ALT", "C680_CABIN_RATE", "C680_CABIN_DIFF", "C680_HYD_PSI", "C680_OXY_L_PSI", "C680_OXY_R_PSI" })
            Cache(v, k);
        return v;
    }

    // The panel's writes, the CVR holds among them, are built in C680Commands ([C680-1]).

    /// <summary>The cabin altitude above which PASS OXY at NORM flows (SOV_Logic.xml Masks_Automatic_Deployement).</summary>
    internal const double PassengerOxygenCabinFt = 14500;

    /// <summary>
    /// The passenger oxygen as the model's own logic runs it (SOV_Logic.xml 1246-1297): <paramref name="forced"/>
    /// (L:Oxy_Flow_Force, PASS OXY ON) always flows; <paramref name="normFlow"/> (L:Oxy_Flow, PASS OXY NORM) flows only
    /// above a 14,500 ft cabin, else it waits for one; neither is off. Invariant culture (CORE-21). Pure.
    /// </summary>
    internal static string PassengerOxygenWords(double normFlow, double forced, double cabinAltitudeFt)
    {
        if (forced >= 0.5) return "Flowing";
        if (normFlow < 0.5) return "Off";
        return cabinAltitudeFt > PassengerOxygenCabinFt
            ? FormattableString.Invariant($"Flowing, cabin above {PassengerOxygenCabinFt:#,0} feet")
            : FormattableString.Invariant($"Automatic, flows above a {PassengerOxygenCabinFt:#,0} foot cabin");
    }

    /// <summary>
    /// The second oxygen bottle's gauge reads nothing real while the aircraft carries one bottle: the model covers it
    /// (SOV_Logic.xml Oxygen_Cover_for_2, shown without L:SW_SOV_OXYGEN_TWO_BOTTLES) and every draw comes from the left
    /// bottle. Pure.
    /// </summary>
    internal static string? RightOxygenWords(bool twoBottles) => twoBottles ? null : "No second bottle";

    internal const string LandingElevationKey = "C680_LDG_ELEV";

    /// <summary>
    /// The Landing Elevation row, in the words of the First Officer's Descent read-back and from the same two avionics
    /// settings (<see cref="AvionicsBusValue"/>): "from the FMS destination", the typed feet, or "not set". The first
    /// read asks the MFD and shows "not yet read"; the value is there on the next refresh.
    /// </summary>
    private bool TryLandingElevationDisplay(string varKey, out string displayText)
    {
        if (varKey != LandingElevationKey) { displayText = string.Empty; return false; }
        displayText = LandingElevationWords(AvionicsBusValue(FirstOfficer.C680.C680FoStateEvaluator.BusTopic.CabinAltitudeMode),
            AvionicsBusValue(FirstOfficer.C680.C680FoStateEvaluator.BusTopic.CabinLandingAltitude));
        return true;
    }

    /// <summary>The row's text from the two settings as read; "not yet read" while either is missing. Pure.</summary>
    internal static string LandingElevationWords(string? mode, string? manualFeet)
        => FirstOfficer.C680.C680FoWords.LandingElevation(mode, manualFeet, FirstOfficer.C680.C680FoReadbacks.CabinModeFms,
            FirstOfficer.C680.C680FoReadbacks.LandingElevationUnset) is { } words
            ? char.ToUpperInvariant(words[0]) + words[1..] : "not yet read";

    private bool TryOxygenDisplay(string varKey, double value, out string displayText)
    {
        displayText = varKey switch
        {
            "C680_OXY_FLOW" => PassengerOxygenWords(value, Live("C680_OXY_FLOW_FORCE"), Live("C680_CABIN_ALT")),
            "C680_OXY_R_PSI" when Has("C680_OXY_TWO") => RightOxygenWords(Live("C680_OXY_TWO") >= 0.5) ?? string.Empty,
            _ => string.Empty
        };
        return displayText.Length > 0;
    }

    // The hydraulic pump switches and their covers, named from one constant each ([VAR-1]).
    private const string LeftHydPump = "Left Engine Hydraulic Pump", RightHydPump = "Right Engine Hydraulic Pump", CoverSuffix = " Cover";

    // The CVR's held buttons: a button and its light are named from one constant ([VAR-1]).
    private const string CvrTest = "CVR Test";
    private const string CvrErase = "CVR Erase";
    private const string HeldButtonSuffix = " (hold)";   // a WinForms button: the screen reader says "button"
    /// <summary>After the release, before the "done": the release write has landed (the BlueBird 757's held buttons wait as long).</summary>
    private const int HeldReleaseReadBackMs = 250;

    /// <summary>
    /// A held button that speaks its own result (<see cref="SpeaksOwnResult"/>), as the BlueBird 757's test buttons
    /// do: "&lt;name&gt; done" once after its release, so the pilot knows the hold is over; null for any other key.
    /// What the test lit is its light's to say (the CVR test light speaks on its own).
    /// </summary>
    private string? HeldDoneLine(string varKey)
        => PressReadBackOf(varKey) == varKey && GetVariables()[varKey].DisplayName is { } name
           && name.EndsWith(HeldButtonSuffix, StringComparison.Ordinal)
            ? name[..^HeldButtonSuffix.Length] + " done"
            : null;
}
