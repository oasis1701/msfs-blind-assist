using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Center Console → Brakes. Both variants.
///
/// ONE control. The wheel brakes themselves are toe pedals — a flight control, flown from
/// the pilot's own hardware or keyboard, and no more a panel item than the stick is. What
/// the panel owns is the parking brake lever and, far more importantly, the things the
/// aeroplane gives a sighted pilot through their feet and nose and gives a blind pilot
/// through nothing at all.
///
/// THE BRAKES REALLY DO FADE, and this is why the panel exists. The model integrates a
/// temperature from braking energy and cools it over time, then:
///
///     if temp >= 400: fade = max(0.1, 1 - (temp - 400) / 500)
///     else:           fade = 1
///
/// so braking authority starts dropping at 400 °C and bottoms out at 850 °C having lost
/// NINETY PERCENT of it. That is the AFM's caution made real — "prolonged permanent
/// braking while taxiing will overheat the brakes and may cause loss of brake capacity
/// and subsequent damage to the airplane" — and the aeroplane has no brake temperature
/// gauge, so a sighted pilot learns it from smell, feel and the aircraft not slowing.
/// A blind pilot has none of those, and would find out on the landing rollout. Both
/// wheels are reported separately because they heat separately.
///
/// THE PARKING BRAKE FOLLOWS THE COWS OPTION. AFM 7.5.2 has the pilot pull the lever and then
/// press the toe pedals to build pressure. With Realistic Parking Brake on (L:REALISTIC_PARKING_BRAKE
/// 1) that is exactly what the model does: while INPUT_PARK is set, BRAKE_PARK:n latches the
/// highest pedal pressure it sees (BRAKE_PEDAL feeds back through its own max), so the handle
/// alone holds 0 percent and pressing the pedals after it latched 97 (measured live on the NG).
/// The pedals are the pilot's own hardware or the sim's Brakes key, which COWS binds to
/// INPUT_BRAKE_BUTTON_BOTH, so a pilot without toe brakes presses that. With the option
/// Simplified, INPUT_PARK takes BRAKE_PRESS straight to 100. Either way the handle is the one
/// panel control; the Park Pressure rows say whether it is holding.
/// </summary>
public partial class CowsDA40Definition
{
    private const string BrakesPanel = "Brakes";

    /// <summary>Where the model starts taking braking authority away.</summary>
    private const double BrakeFadeOnsetC = 400.0;

    /// <summary>Where the model's fade multiplier reaches its 0.1 floor: 1 - (850 - 400) / 500.</summary>
    private const double BrakeFadeFloorC = 850.0;

    private static Dictionary<string, SimVarDefinition> BuildBrakeVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        v["DA40_BRAKE_PARK"] = new SimVarDefinition
        {
            Name = "INPUT_PARK",
            DisplayName = "Parking Brake",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Released",
                [1] = "Set"
            }
        };

        // ---------- Status ----------

        // ⚠️ What the parking brake HOLDS, never BRAKE_PRESS alone: that is the pedals or the
        // parking brake, whichever is higher, so pressing the pedals read as a set parking brake.
        // A failed brake line latches BRAKE_PARK and carries no pressure, so the row is the lower
        // of the two (ParkPressurePercent); the line pressure is cached, silent, on no panel.
        AddReadout(v, "DA40_BRAKE_PRESS_L", "BRAKE_PARK:1", "Park Pressure Left", "percent", "F0");
        AddReadout(v, "DA40_BRAKE_PRESS_R", "BRAKE_PARK:2", "Park Pressure Right", "percent", "F0");
        AddCachedReadout(v, "DA40_BRAKE_LINE_L", "BRAKE_PRESS:1", "Brake Line Pressure Left", "number", "F0");
        AddCachedReadout(v, "DA40_BRAKE_LINE_R", "BRAKE_PRESS:2", "Brake Line Pressure Right", "number", "F0");

        // Temperature and what it has cost. Neither is a cockpit gauge on this aeroplane
        // — see the class comment for why they are here anyway.
        AddReadout(v, "DA40_BRAKE_TEMP_L", "BRAKE_TEMP:1", "Brake Temperature Left", "celsius", "F0");
        AddReadout(v, "DA40_BRAKE_TEMP_R", "BRAKE_TEMP:2", "Brake Temperature Right", "celsius", "F0");

        // NAMED "effectiveness" and always rendered as a PERCENTAGE. The first labelling
        // was "Braking Left: full", which reads as "the left brake is fully applied" -
        // the opposite kind of fact from the one being reported. A percentage cannot be
        // misread that way.
        AddBrakeFade(v, "DA40_BRAKE_FADE_L", "BRAKE_FADE:1", "Brake Effectiveness Left");
        AddBrakeFade(v, "DA40_BRAKE_FADE_R", "BRAKE_FADE:2", "Brake Effectiveness Right");

        // How hard each wheel is being braked, whatever is doing it: the pedals, the parking
        // brake, drag or fade (EX.xml 154-182). A dragging brake heats for no reason, and it is
        // invisible otherwise. Not the pedals themselves: the model has no such figure.
        AddWheelBrake(v, "DA40_BRAKE_PEDAL_L", "BRAKE LEFT POSITION", "Left Brake");
        AddWheelBrake(v, "DA40_BRAKE_PEDAL_R", "BRAKE RIGHT POSITION", "Right Brake");

        return v;
    }

    private static void AddBrakeFade(Dictionary<string, SimVarDefinition> v, string key,
        string lvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = lvar,
            DisplayName = display,
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F2"
        };
    }

    private static void AddWheelBrake(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = SimVarType.SimVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };
    }

    private static readonly List<string> BrakeControls = new()
    {
        "DA40_BRAKE_PARK"
    };

    private static readonly List<string> BrakeDisplay = new()
    {
        "DA40_BRAKE_PRESS_L",
        "DA40_BRAKE_PRESS_R",
        "DA40_BRAKE_TEMP_L",
        "DA40_BRAKE_TEMP_R",
        "DA40_BRAKE_FADE_L",
        "DA40_BRAKE_FADE_R",
        "DA40_BRAKE_PEDAL_L",
        "DA40_BRAKE_PEDAL_R"
    };

    private bool HandleBrakeSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        if (varKey != "DA40_BRAKE_PARK") return false;

        simConnect.SetLVar("INPUT_PARK", value >= 0.5 ? 1 : 0);
        return true;
    }

    private double? _brakeLineLeft;
    private double? _brakeLineRight;

    /// <summary>Captures the pressure in each brake line as the batch delivers it.</summary>
    private void NoteBrakeLinePressure(string varKey, double value)
    {
        if (varKey == "DA40_BRAKE_LINE_L") _brakeLineLeft = value;
        else if (varKey == "DA40_BRAKE_LINE_R") _brakeLineRight = value;
    }

    /// <summary>
    /// What the parking brake holds on one wheel: what it latched, and no more than its line
    /// carries. An undelivered line limits nothing.
    /// </summary>
    internal static double ParkPressurePercent(double latched, double? line)
        => line is double l ? Math.Min(latched, l) : latched;

    /// <summary>
    /// Brake temperature and fade in words. A multiplier is not a reading a pilot can act
    /// on; "half your braking is gone" is.
    /// </summary>
    private bool TryGetBrakeDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = "";

        switch (varKey)
        {
            case "DA40_BRAKE_PRESS_L":
            case "DA40_BRAKE_PRESS_R":
                displayText = FormattableString.Invariant(
                    $"{ParkPressurePercent(value, varKey == "DA40_BRAKE_PRESS_L" ? _brakeLineLeft : _brakeLineRight):0} percent");
                return true;

            case "DA40_BRAKE_TEMP_L":
            case "DA40_BRAKE_TEMP_R":
                if (!TryUnitText("celsius", value, "F0", out string temperature))
                    temperature = FormattableString.Invariant($"{value:0} degrees celsius");
                displayText = temperature + (value >= BrakeFadeFloorC ? ", RED — braking down to a tenth"
                    : value >= BrakeFadeOnsetC ? ", HOT — losing braking"
                    : ", cool");
                return true;

            case "DA40_BRAKE_FADE_L":
            case "DA40_BRAKE_FADE_R":
                displayText = value >= 0.995
                    ? "100 percent"
                    : $"{value * 100:0} percent, FADED";
                return true;
        }

        return false;
    }
}
