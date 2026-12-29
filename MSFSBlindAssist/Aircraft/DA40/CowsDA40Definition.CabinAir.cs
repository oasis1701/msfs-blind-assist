using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Center Console → Cabin Heat and Vent. Both variants.
///
/// Two levers, both modelled inside `Component ID="PASSENGER"` on both variants:
///
///     ASOBO_PASSENGER_Lever_Cabin_Air_Template   on PRESSURIZATION_Switch_Bleed
///     ASOBO_PASSENGER_Lever_Cabin_Heat_Template  on PASSENGER_Switch_Cabin_Heat
///
/// ⚠️ Never delete this panel because a search of the package for "cabin", "heat", "air" or
/// "vent" finds nothing: the component is named after the occupants, and the air lever's node
/// is PRESSURIZATION_Switch_Bleed, a name Asobo reuses across aircraft.
///
/// They drive L:XMLVAR_CabinAir and L:XMLVAR_CabinHeat, 0 to 100. Nothing in the package reads
/// either, and MSFS has no cabin-temperature SimVar (the closest are AMBIENT and TOTAL AIR
/// TEMPERATURE, both outside air), so there is no cabin temperature to show.
///
/// What the scan carries instead is what decides where these go: the outside air temperature
/// and, on the NG, the coolant temperature — its cabin heat comes off the engine heat
/// exchanger, so a cold engine has no heat to give whatever the lever is doing.
///
/// The DA40 is not pressurized and neither lever has anything to do with cabin altitude. There
/// is no air conditioning either: the AFM never mentions it, and the cockpit has no control
/// for one.
/// </summary>
public partial class CowsDA40Definition
{
    private const string CabinAirPanel = "Cabin Heat and Vent";

    private static Dictionary<string, SimVarDefinition> BuildCabinAirVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // A genuine 0-100 percentage, so a slider is right here — unlike the trim and the
        // standby subscale, whose ranges MainForm's TrackBar cannot express.
        //
        // XMLVAR_CabinHeat / XMLVAR_CabinAir appear nowhere in the package, which is no
        // evidence against them: the templates are Asobo's, so the variables they declare live
        // in the simulator's base library. The names hold a write, but a nonexistent L:var does
        // too (DBG-7), and the base template is streamed, not on disk, so the binding is
        // unconfirmed. If it is ever shown dead, find what the Asobo template declares; do not
        // delete the controls.
        AddCabinLever(v, "DA40_CABIN_HEAT_SET", "XMLVAR_CabinHeat", "Cabin Heat");
        AddCabinLever(v, "DA40_CABIN_AIR_SET", "XMLVAR_CabinAir", "Cabin Air");

        // ---------- Status ----------

        // What actually decides where the levers go. Not cabin temperature - there is no
        // such thing in this simulator - but the two things a pilot would reason from.
        v["DA40_CABIN_OAT"] = new SimVarDefinition
        {
            Name = "AMBIENT TEMPERATURE",
            DisplayName = "Outside Air",
            Type = SimVarType.SimVar,
            Units = "celsius",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };

        // The coolant row is the Engine Start panel's DA40_START_COOLANT_TEMP, on DISP_WT (the
        // coolant, or water, temperature). Never DISP_CT: it reads 0 with the engine hot
        // (measured live: DISP_CT 0, DISP_WT 81, the EIS coolant needle at 59 per cent of its
        // arc), and the package never names what it is. No second definition here: a display
        // row needs a key, not a definition of its own.

        return v;
    }

    private static void AddCabinLever(Dictionary<string, SimVarDefinition> v, string key,
        string lvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = lvar,
            DisplayName = display,
            Type = SimVarType.LVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = false,
            RenderAsSlider = true,
            Format = "F0"
        };
    }

    private static readonly List<string> CabinAirControls = new()
    {
        "DA40_CABIN_HEAT_SET",
        "DA40_CABIN_AIR_SET"
    };

    /// <summary>
    /// Variant-dependent, because only one of these engines has coolant. The NG's Austro is
    /// liquid-cooled and its cabin heat comes off the engine heat exchanger, so the coolant
    /// temperature says whether there is any heat to be had. The XLS's Lycoming is air-cooled
    /// and takes its cabin heat from an exhaust muff, so it has no coolant temperature to show.
    /// </summary>
    private List<string> CabinAirDisplayFor() => IsNG
        ? new List<string> { "DA40_CABIN_OAT", "DA40_START_COOLANT_TEMP" }
        : new List<string> { "DA40_CABIN_OAT" };

    private bool HandleCabinAirSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        if (varKey != "DA40_CABIN_HEAT_SET" && varKey != "DA40_CABIN_AIR_SET") return false;

        double pct = Math.Clamp(value, 0, 100);
        simConnect.SetLVar(varKey == "DA40_CABIN_HEAT_SET" ? "XMLVAR_CabinHeat" : "XMLVAR_CabinAir", pct);
        return true;
    }
}
