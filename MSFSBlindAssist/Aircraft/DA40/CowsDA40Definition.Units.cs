using System;
using System.Collections.Generic;
using System.Globalization;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// MSFSBA answers in the units the PILOT set on the G1000, not in its own.
///
/// A pilot who switches the MFD's Aux System Setup page to kilograms has said what they
/// want to hear, so every panel follows it. Same for temperature, distance and speed,
/// altitude and vertical speed, and fuel. A panel in other units would be the aeroplane
/// disagreeing with itself, on a display a blind pilot cannot cross-check.
///
/// WHERE THE SETTINGS LIVE, and why they arrive the way they do. They are not SimVars and
/// not L:vars: they are Working Title user settings held by the instrument's own
/// <c>settingSaveManager</c> and persisted into the aeroplane's profile
/// (<c>DA40.profile_1</c>). Nothing outside the instrument can read them, so they come down
/// the Coherent socket as a row on the ordinary scrape — no extra round trip, and no new
/// connection. ⚠️ BOTH DISPLAYS CARRY THE SAME SIX (verified live: the settings are shared
/// over the instrument bus), which is what makes this work with no display window open at
/// all — the always-on CAS monitor holds a socket to the PFD, and the PFD's copy is as good
/// as the MFD's.
///
/// UNTIL A SCRAPE ARRIVES the defaults below stand, and they are the G1000's own factory
/// defaults — nautical, feet, celsius, pounds, gallons.
///
/// ⚠️ NAV ANGLE IS DELIBERATELY NOT APPLIED, and this is a decision rather than an
/// omission. Magnetic-to-true is not a unit conversion; it is a change of DATUM that needs
/// the local variation, and — far more importantly — the heading bug and the course are
/// WRITTEN by MSFSBA's panels through <c>AUTOPILOT HEADING LOCK DIR</c> and
/// <c>NAV OBS</c>, both of which are magnetic. Displaying a true bearing in a field the
/// pilot then types a number into would put the aeroplane on a heading several degrees off
/// the one they asked for, silently. The setting is READ and reported in the scan so the
/// pilot knows what the G1000 is showing; nothing else changes.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>The row the agent emits. Change one and change the other.</summary>
    private const string UnitsRowPrefix = "Display units: ";

    private string _unitDistance = "nautical";
    private string _unitAltitude = "feet";
    private string _unitTemperature = "celsius";
    private string _unitWeight = "pounds";
    private string _unitFuel = "gallons";
    private string _unitBearings = "magnetic";
    private string _unitPressure = "inches";

    /// <summary>What the G1000 is set to, for the tests and for anything that wants to ask.</summary>
    public string DisplayUnitWeight => _unitWeight;
    public string DisplayUnitTemperature => _unitTemperature;
    public string DisplayUnitDistance => _unitDistance;
    public string DisplayUnitAltitude => _unitAltitude;
    public string DisplayUnitFuel => _unitFuel;
    public string DisplayUnitBearings => _unitBearings;
    public string DisplayUnitPressure => _unitPressure;

    /// <summary>True when the pilot has the G1000 set to hectopascals.</summary>
    public bool PressureInHectopascals => _unitPressure == "hectopascals";

    /// <summary>
    /// Picks the units off a display scrape. Called from the CAS monitor and from both
    /// display windows, because whichever of them holds a socket is the one that can see
    /// them — and only one of them can hold each socket at a time.
    /// </summary>
    public void NoteDisplayUnits(IEnumerable<string> rows)
    {
        foreach (string row in rows)
        {
            if (!row.StartsWith(UnitsRowPrefix, StringComparison.Ordinal)) continue;

            string before = _unitWeight + _unitTemperature + _unitDistance +
                            _unitAltitude + _unitFuel + _unitBearings + _unitPressure;

            foreach (string pair in row.Substring(UnitsRowPrefix.Length).Split(','))
            {
                var bits = pair.Trim().Split(' ');
                if (bits.Length < 2) continue;

                // The value can be two words ("imperial gallons"), so it is everything
                // after the dimension rather than the next token.
                string value = string.Join(" ", bits, 1, bits.Length - 1).Trim().ToLowerInvariant();
                if (value.Length == 0) continue;

                switch (bits[0].Trim().ToLowerInvariant())
                {
                    case "bearings": _unitBearings = value; break;
                    case "distance": _unitDistance = value; break;
                    case "altitude": _unitAltitude = value; break;
                    case "temperature": _unitTemperature = value; break;
                    case "weight": _unitWeight = value; break;
                    case "fuel": _unitFuel = value; break;
                    case "pressure": _unitPressure = value; break;
                }
            }

            string after = _unitWeight + _unitTemperature + _unitDistance +
                           _unitAltitude + _unitFuel + _unitBearings + _unitPressure;

            // NOT ANNOUNCED. The pilot has just changed it on the MFD and the display
            // window read the field back as they did — saying it again from a background
            // monitor is the second announcement of one action. It is logged, and the scan
            // carries the current setting for anyone who wants to check.
            if (before != after)
            {
                Log.Debug("DA40", $"Display units now: {row.Substring(UnitsRowPrefix.Length)}");
            }
            return;
        }
    }

    /// <summary>
    /// Renders a measured value in the units the pilot chose, or returns false when this
    /// variable is not one of the measured kinds and the caller should format it its own
    /// way.
    ///
    /// The DIMENSION comes from the variable's own declared unit, never from its name: a
    /// variable measured in <c>celsius</c> is a temperature whatever it is called, and a
    /// name-matching rule would have to be extended for every new readout and would be
    /// wrong the first time somebody wrote OIL_TEMP_SWITCH.
    /// </summary>
    private bool TryUnitText(string? nativeUnits, double value, string? format, out string text)
    {
        text = "";
        if (string.IsNullOrWhiteSpace(nativeUnits)) return false;

        double converted = value;
        string spoken;

        switch (nativeUnits)
        {
            case "celsius":
                if (_unitTemperature == "fahrenheit") { converted = value * 9.0 / 5.0 + 32.0; spoken = "degrees fahrenheit"; }
                else spoken = "degrees celsius";
                break;

            // The XLS's cylinder gauges are drawn in Fahrenheit; the same setting decides.
            case "fahrenheit":
                if (_unitTemperature == "fahrenheit") spoken = "degrees fahrenheit";
                else { converted = (value - 32.0) * 5.0 / 9.0; spoken = "degrees celsius"; }
                break;

            case "pounds":
                if (_unitWeight == "kilograms") { converted = value * KgPerLb; spoken = "kilograms"; }
                else spoken = "pounds";
                break;

            case "gallons":
            case "gallons per hour":
            {
                // "per hour" rides along so one table serves quantity and flow.
                string per = nativeUnits.EndsWith("per hour", StringComparison.Ordinal) ? " per hour" : "";
                switch (_unitFuel)
                {
                    case "liters":
                    case "litres":
                        converted = value * LitresPerGallon; spoken = "litres" + per; break;
                    case "imperial gallons":
                        converted = value * ImperialGallonsPerGallon; spoken = "imperial gallons" + per; break;
                    default:
                        // Anything else - the Garmin also offers weight-based fuel - is
                        // left alone rather than guessed at: converting gallons to pounds
                        // needs the fuel's density, and inventing one would put a wrong
                        // number in front of a pilot planning a flight on it.
                        spoken = "gallons" + per; break;
                }
                break;
            }

            case "knots":
                if (_unitDistance == "metric") { converted = value * KmhPerKnot; spoken = "kilometres per hour"; }
                else spoken = "knots";
                break;

            case "feet":
                if (_unitAltitude == "meters" || _unitAltitude == "metres")
                { converted = value * MetresPerFoot; spoken = "metres"; }
                else spoken = "feet";
                break;

            case "feet per minute":
                if (_unitAltitude == "meters" || _unitAltitude == "metres")
                { converted = value * MetresPerFoot; spoken = "metres per minute"; }
                else spoken = "feet per minute";
                break;

            case "feet per second":
                if (_unitAltitude == "meters" || _unitAltitude == "metres")
                { converted = value * MetresPerFoot; spoken = "metres per second"; }
                else spoken = "feet per second";
                break;

            default:
                return false;
        }

        text = converted.ToString(format, CultureInfo.InvariantCulture) + " " + spoken;
        return true;
    }

    /// <summary>
    /// The unit a pilot hears for a readout registered <c>"number"</c>, as every L:var must be
    /// (DA40S-3), each read from the model's own arithmetic. A key that is not here speaks no unit:
    /// the package does not say what it measures.
    /// </summary>
    private static readonly Dictionary<string, string> PilotUnits = new(StringComparer.Ordinal)
    {
        // Watts over 7200 at two updates a second: watt hours, on all three batteries.
        ["DA40_ELEC_BATT_CAPACITY"] = "watt hours",
        ["DA40_ELEC_BATT_ECU_CAPACITY"] = "watt hours",
        ["DA40_ELEC_BATT_EMER_CAPACITY"] = "watt hours",

        ["DA40_ENG_BLOCK_TEMP"] = "celsius",
        ["DA40_ENG_RAD_TEMP"] = "celsius",
        ["DA40_PITOT_TEMP"] = "celsius",
        ["DA40_PRIME_LINE_TEMP"] = "celsius",

        // How far each thermostat is open (0 to 1 in the model, scaled on the definition).
        ["DA40_ENG_THERMOSTAT"] = "percent",
        ["DA40_XLS_OIL_THERMOSTAT"] = "percent",
        ["DA40_ENG_COOLANT_LEVEL"] = "percent",
        ["DA40_ENG_COOLANT_LEAK_RATE"] = "percent",
        ["DA40_ICE_FILTER"] = "percent",
        ["DA40_STBY_GYRO_SPEED"] = "percent",

        // Every damage counter is capped at 100.
        ["DA40_DAMAGE_BLOCK_RAW"] = "percent",
        ["DA40_DAMAGE_OIL_RAW"] = "percent",
        ["DA40_DAMAGE_TURBO_RAW"] = "percent",
        ["DA40_DAMAGE_FUEL_RAW"] = "percent",
        ["DA40_DAMAGE_FUEL_PUMP_1"] = "percent",
        ["DA40_DAMAGE_FUEL_PUMP_2"] = "percent",
        ["DA40_XLS_OIL_DAMAGE"] = "percent",

        ["DA40_ECU_RUNTIME_A"] = "hours",
        ["DA40_ECU_RUNTIME_B"] = "hours",

        ["DA40_XLS_VAR_ALT_OFF"] = "feet",
        ["DA40_XLS_VAR_PROP_LO"] = "rpm",
        ["DA40_XLS_VAR_PROP_HI"] = "rpm",
        ["DA40_XLS_PRIME_SYS_GRAM"] = "grams",
        ["DA40_XLS_PRIME_SPIDER_GRAM"] = "grams",
        ["DA40_XLS_PRIME_LINE_GRAM_1"] = "grams",
        ["DA40_XLS_PRIME_LINE_GRAM_2"] = "grams",
        ["DA40_XLS_PRIME_LINE_GRAM_3"] = "grams",
        ["DA40_XLS_PRIME_LINE_GRAM_4"] = "grams",
    };

    /// <summary>What <paramref name="def"/>'s value is measured in, for the pilot.</summary>
    private static string PilotUnit(string varKey, SimConnect.SimVarDefinition def)
        => PilotUnits.TryGetValue(varKey, out string? unit) ? unit : def.Units;

    /// <summary>A zero that was rounded from below: "-0", "-0.0", never "-0.4".</summary>
    private static readonly System.Text.RegularExpressions.Regex MinusZero =
        new(@"(?<![\w.])-(?=0(?:\.0+)?(?![\d.]))", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// A row's text with no minus on a zero: .NET formats -0.04 as "-0.0", which a screen reader
    /// says as "minus zero". Applied once, to every row (<see cref="TryGetDisplayOverride"/>).
    /// </summary>
    internal static string WithoutMinusZero(string text)
        => text.Contains("-0", StringComparison.Ordinal) ? MinusZero.Replace(text, "") : text;

    /// <summary>
    /// A temperature DIFFERENCE measured in Fahrenheit degrees (a drop below a peak, a spread),
    /// in the pilot's unit. ⚠️ Scaled by 5/9 and NEVER offset by 32 (DA40A-23): the absolute
    /// conversion in <see cref="TryUnitText"/> would turn a 32 F drop into 0 degrees celsius.
    /// </summary>
    private string FahrenheitDifferenceText(double deltaF)
    {
        bool celsius = _unitTemperature != "fahrenheit";
        double converted = celsius ? deltaF * 5.0 / 9.0 : deltaF;
        return converted.ToString("F0", CultureInfo.InvariantCulture)
            + (celsius ? " degrees celsius" : " degrees fahrenheit");
    }

    /// <summary>
    /// The conversion factors, owned here for the whole partial class: never copy one into
    /// another partial.
    /// </summary>
    private const double LitresPerGallon = 3.785411784;
    private const double ImperialGallonsPerGallon = 0.83267418;
    private const double KmhPerKnot = 1.852;
    private const double MetresPerFoot = 0.3048;
}
