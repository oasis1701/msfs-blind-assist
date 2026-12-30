using System.Collections.Generic;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The XLS engine detail behind the gauges: the engine's per-airframe VARIATION, the priming
/// charge line by line, per-plug fouling power, the unindexed block and oil damage, and the oil
/// cooler. From FS Copilot's `Definitions/COWS_DA40XLS.yaml` (DA40-17); every name has a writer in
/// the model's own Logic.xml — `ENG_MAG_FOUL_PWR:nX` is `sqrt(DAMAGE_MAG_FOUL:nX / 100) * 0.8`, so
/// its resting 0 is a CLEAN PLUG.
///
/// ⚠️ Five names the YAML lists are deliberately not bound, by the DISP_ rule (DA40E-9):
/// `CHT_C:n`, `CHT_PROBE:n`, `EGT_PROBE:n`, `EGT_DELTA:n` and `OT_PROBE` all sit BEHIND an indication this definition already reads — `DISP_CHT:n`, `DISP_EGT:n`,
/// `DISP_LEAN_DELTA:n` and the oil temperature gauge. The XLS models
/// `FAILURES_DISP_CHT`/`_EGT`, so reading the probe would show a blind pilot a perfect
/// temperature off a dead gauge and defeat a failure class COWS deliberately built. A
/// quantity with NO indication — the oil cooler, the variation spreads, the priming
/// charge, damage — is exposed from the model, because there is no indication to defeat.
///
/// Four more are absent from the installed XLS package (COWS 1.2.0): `LIGHTING_PANEL_1`,
/// `LIGHTING_GLARESHIELD_1`, `ATT_CAGE_IsDown` and `RESET_ECU` (the last is NG-only, where it is
/// bound). Binding one would give a row sitting at 0 for ever. `AFCS_FAIL_AIL/ELE/TRIM` are the
/// PFD's ROLL, PTCH and PTRM warnings, which reach the pilot through the CAS reader (the agent's
/// A.cas reads the short-text box).
/// </summary>
public partial class CowsDA40Definition
{
    private const string VariationPanel = "Engine Variation";

    // ==================================================================================
    // The engine's own build
    //
    // ⚠️ The set whose all-zero state makes the aeroplane silently unstartable (DA40X-5).
    // POH p.5's performance variation: fuel pressure is a PRODUCT of FUEL_SPREAD_PRESSURE
    // and the idle jet is multiplied by SPREAD_INJ_TRIM, so a zero spread is zero fuel,
    // structurally and for ever — with no CAS message, no failure flag, and fuel pressure
    // simply reading 0. SPREAD_SET and STATE_CYL_SPREAD_SET are the two latches that gate
    // regeneration, and in the trapped state they read 1, "already done".
    // ==================================================================================

    private static Dictionary<string, SimVarDefinition> BuildXlsVariationVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // Rolled by one block of the model's logic (Logic 5540ff).
        XlsNum(v, "DA40_XLS_VAR_INJ_TRIM", "SPREAD_INJ_TRIM", "Injector Trim");
        XlsNum(v, "DA40_XLS_VAR_OIL_PRESSURE", "SPREAD_OP", "Oil Pressure Variation");
        XlsNum(v, "DA40_XLS_VAR_OIL_COOLING", "SPREAD_OC", "Oil Cooling Variation");
        XlsNum(v, "DA40_XLS_VAR_OIL_BYPASS", "OP_SPREAD_BYPASS", "Oil Bypass Variation");
        XlsNum(v, "DA40_XLS_VAR_ROUGHNESS", "SPREAD_ROUGH", "Roughness Threshold");
        XlsNum(v, "DA40_XLS_VAR_MAG_TIMING", "MAG_SPREAD_TIMING", "Magneto Timing Variation");
        XlsNum(v, "DA40_XLS_VAR_THROTTLE", "THROTTLE_SPREAD", "Throttle Variation");

        // The governor's own travel, in rpm — rolled as 1450 to 1470 low and 2670 to 2690
        // high; 1469.86 / 2676.38 on the probed engine. INPUT_PROPELLER maps linearly onto
        // this span.
        XlsRpm(v, "DA40_XLS_VAR_PROP_LO", "PROP_SPREAD_LO", "Governor Low Limit");
        XlsRpm(v, "DA40_XLS_VAR_PROP_HI", "PROP_SPREAD_HI", "Governor High Limit");

        // These three are not engine variation: they are the STANDBY INSTRUMENTS'. SPREAD_AIR
        // scales the standby airspeed computation (Inputs 1266) and SPREAD_ALT/_OFF the standby
        // altimeter, as (indicated + offset) * multiplier (IN.xml 561ff). They are rolled by the
        // same block as the engine's, but these self-heal from an all-zero set and the engine's
        // do not.
        XlsNum(v, "DA40_XLS_VAR_AIR", "SPREAD_AIR", "Standby Airspeed Variation");
        XlsNum(v, "DA40_XLS_VAR_ALT", "SPREAD_ALT", "Standby Altimeter Variation");
        XlsNum(v, "DA40_XLS_VAR_ALT_OFF", "SPREAD_ALT_OFF", "Standby Altimeter Offset");

        for (int c = 1; c <= 4; c++)
        {
            // Cylinder 1's L:var also carries the Mixture panel's EGT Spread row
            // (DA40_XLS_EGT_SPREAD); both are OnRequest, so the two keys may share it (VAR-7).
            XlsNum(v, $"DA40_XLS_EGT_SPREAD_{c}", $"CYL_SPREAD_EGT:{c}",
                $"Cylinder {c} EGT Variation");

            XlsNum(v, $"DA40_XLS_INJ_SPREAD_{c}", $"CYL_SPREAD_INJ:{c}",
                $"Cylinder {c} Injector Variation");
            XlsNum(v, $"DA40_XLS_COOL_SPREAD_{c}", $"CYL_SPREAD_COOL:{c}",
                $"Cylinder {c} Cooling Variation");
        }

        // The way out of an all-zero set is the engine damage reset, and nothing else. The POH:
        // "The performance variations are randomly generated, saved, and can be regenerated by
        // resetting the engine damage in the G1000 engine page menu." The two latches below read
        // YES in that state too, so neither is evidence.
        XlsBool(v, "DA40_XLS_VAR_SET", "SPREAD_SET", "Engine Variation Generated");
        // State-saved (systems.cfg [LocalVars]). Besides 0 and 1
        // it has two FIXED presets the logic honours instead of rolling dice (Logic 6137ff):
        // 69 sets every variation to nominal, 420 the same with the injectors 5 % rich and a
        // higher roughness threshold.
        XlsBool(v, "DA40_XLS_VAR_CYL_SET", "STATE_CYL_SPREAD_SET", "Cylinder Variation Generated");
        v["DA40_XLS_VAR_CYL_SET"].ValueDescriptions = new Dictionary<double, string>
        {
            [0] = "No",
            [1] = "Yes",
            [69] = "Fixed, no variation",
            [420] = "Fixed, injectors 5 percent rich"
        };

        return v;
    }

    /// <summary>The variation panel is READ-ONLY: nothing here is a control.</summary>
    private static List<string> XlsVariationDisplay()
    {
        var l = new List<string>
        {
            // Fuel pressure's own spread is already bound, on the Engine Start panel,
            // where it is the start-readiness check. It belongs in this list too — it is
            // the first member of the set a pilot would look at.
            "DA40_XLS_START_READY",
            "DA40_XLS_VAR_INJ_TRIM",
            "DA40_XLS_VAR_OIL_PRESSURE",
            "DA40_XLS_VAR_OIL_COOLING",
            "DA40_XLS_VAR_OIL_BYPASS",
            "DA40_XLS_VAR_ROUGHNESS",
            "DA40_XLS_VAR_MAG_TIMING",
            "DA40_XLS_VAR_THROTTLE",
            "DA40_XLS_VAR_PROP_LO",
            "DA40_XLS_VAR_PROP_HI"
        };

        for (int c = 1; c <= 4; c++) l.Add($"DA40_XLS_EGT_SPREAD_{c}");
        for (int c = 1; c <= 4; c++) l.Add($"DA40_XLS_INJ_SPREAD_{c}");
        for (int c = 1; c <= 4; c++) l.Add($"DA40_XLS_COOL_SPREAD_{c}");

        l.Add("DA40_XLS_VAR_SET");
        l.Add("DA40_XLS_VAR_CYL_SET");
        return l;
    }

    // ==================================================================================
    // Priming, line by line
    //
    // The Lycoming has no primer: the idle jet loads the induction with the pump on and
    // the mixture forward. Beside the charge sitting OUTSIDE the cylinders (the Priming state),
    // this is the FUEL SYSTEM itself filling: the spider and the four injector lines, each with
    // its own gram count and its own primed latch. The latch
    // thresholds are the model's: the system primes above 18 g and drops below 1 g, the
    // spider above 2.49 g and drops below 0.2, a line above 1.99 g and drops below 0.2.
    // ==================================================================================

    private static Dictionary<string, SimVarDefinition> BuildXlsPrimingDetailVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        XlsGram(v, "DA40_XLS_PRIME_SYS_GRAM", "ENG_FUEL_SYSTEM_GRAM", "Fuel System Charge");
        XlsBool(v, "DA40_XLS_PRIME_SYS_PRIMED", "ENG_FUEL_SYSTEM_PRIMED", "Fuel System Primed");

        XlsGram(v, "DA40_XLS_PRIME_SPIDER_GRAM", "ENG_FUEL_LINE_GRAM:S", "Spider Charge");
        XlsBool(v, "DA40_XLS_PRIME_SPIDER_PRIMED", "ENG_FUEL_LINE_PRIMED:S", "Spider Primed");

        for (int c = 1; c <= 4; c++)
        {
            XlsGram(v, $"DA40_XLS_PRIME_LINE_GRAM_{c}", $"ENG_FUEL_LINE_GRAM:{c}",
                $"Cylinder {c} Line Charge");
            XlsBool(v, $"DA40_XLS_PRIME_LINE_PRIMED_{c}", $"ENG_FUEL_LINE_PRIMED:{c}",
                $"Cylinder {c} Line Primed");
        }

        XlsBool(v, "DA40_XLS_PRIME_START_MIXTURE", "START_MIXTURE_START",
            "Start Mixture Engaged");

        return v;
    }

    private static List<string> XlsPrimingDetailDisplay()
    {
        var l = new List<string>
        {
            "DA40_XLS_PRIME_SYS_GRAM",
            "DA40_XLS_PRIME_SYS_PRIMED",
            "DA40_XLS_PRIME_SPIDER_GRAM",
            "DA40_XLS_PRIME_SPIDER_PRIMED"
        };
        for (int c = 1; c <= 4; c++)
        {
            l.Add($"DA40_XLS_PRIME_LINE_GRAM_{c}");
            l.Add($"DA40_XLS_PRIME_LINE_PRIMED_{c}");
        }
        l.Add("DA40_XLS_PRIME_START_MIXTURE");
        return l;
    }

    // ==================================================================================
    // Per-plug fouling power, the oil cooler, and the damage the XLS spells unindexed
    // ==================================================================================

    private static Dictionary<string, SimVarDefinition> BuildXlsEngineDetailVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // The spark each plug has LOST to fouling: 0 is a clean plug, 80 percent the worst.
        // MSFSBA already reads how fouled each plug IS (DAMAGE_MAG_FOUL:nL/nR); this is what
        // that fouling costs it, and it is what the firing test is actually compared against.
        for (int c = 1; c <= 4; c++)
        {
            XlsNum(v, $"DA40_XLS_FOUL_PWR_{c}L", $"ENG_MAG_FOUL_PWR:{c}L",
                $"Cylinder {c} Left Plug Power Lost");
            XlsNum(v, $"DA40_XLS_FOUL_PWR_{c}R", $"ENG_MAG_FOUL_PWR:{c}R",
                $"Cylinder {c} Right Plug Power Lost");
            XlsNum(v, $"DA40_XLS_FOUL_RATE_{c}", $"DAMAGE_MAG_FOUL_RATE:{c}",
                $"Cylinder {c} Fouling Rate");
        }

        // The oil COOLER and its thermostat. Neither has a gauge — the oil TEMPERATURE
        // does, and is read from its indication — so both are exposed from the model.
        XlsCelsius(v, "DA40_XLS_OIL_COOLER_TEMP", "OC_TEMPERATURE", "Oil Cooler Temperature");
        // How far it is open, 0 to 1 in the model.
        XlsNum(v, "DA40_XLS_OIL_THERMOSTAT", "OC_THERMOSTAT", "Oil Thermostat");
        v["DA40_XLS_OIL_THERMOSTAT"].Scale = 100;
        v["DA40_XLS_OIL_THERMOSTAT"].Format = "F0";

        // ⚠️ THE XLS SPELLS THESE THREE WITHOUT AN INDEX. The NG's DAMAGE_BLOCK:1 /
        // DAMAGE_OIL:1 / HEALTH_OIL:1 do not exist on this airframe — reading one returns
        // a phantom 0, which is indistinguishable from an undamaged engine.
        XlsNum(v, "DA40_XLS_OIL_DAMAGE", "DAMAGE_OIL", "Oil Damage");
        v["DA40_XLS_OIL_DAMAGE"].Format = "F1";
        XlsNum(v, "DA40_XLS_OIL_HEALTH", "HEALTH_OIL", "Oil Health");
        XlsNum(v, "DA40_XLS_DUST_DAMAGE", "DAMAGE_DUST", "Dust Damage");

        return v;
    }

    /// <summary>
    /// The XLS's health on the same 0 to 100 as the NG's (DA40E-14). ⚠️ Never read raw: the model
    /// publishes <c>1 - DAMAGE_CYL / 1000</c> for a cylinder and <c>1 - DAMAGE_OIL / 200</c> for the
    /// oil system, with damage capped at 100, so a destroyed cylinder reads 0.90 and a destroyed
    /// oil system 0.50.
    /// </summary>
    internal static double XlsHealthPercent(string varKey, double raw)
    {
        double span = varKey == "DA40_XLS_OIL_HEALTH" ? 2.0 : 10.0;
        return Math.Clamp(1.0 - (1.0 - raw) * span, 0, 1) * 100.0;
    }

    private static bool TryGetXlsEngineDetailDisplayOverride(string varKey, double value, out string text)
    {
        if (varKey == "DA40_XLS_OIL_HEALTH" || varKey.StartsWith("DA40_XLS_CYL_HEALTH_", StringComparison.Ordinal))
        {
            text = FormattableString.Invariant($"{XlsHealthPercent(varKey, value):F0} percent");
            return true;
        }

        if (varKey.StartsWith("DA40_XLS_FOUL_PWR_", StringComparison.Ordinal))
        {
            text = FormattableString.Invariant($"{value * 100:F0} percent");
            return true;
        }

        text = "";
        return false;
    }

    private static List<string> XlsMagnetoDetailDisplay()
    {
        var l = new List<string>();
        for (int c = 1; c <= 4; c++)
        {
            l.Add($"DA40_XLS_FOUL_PWR_{c}L");
            l.Add($"DA40_XLS_FOUL_PWR_{c}R");
            l.Add($"DA40_XLS_FOUL_RATE_{c}");
        }
        return l;
    }

    /// <summary>
    /// The standby instruments' own variation - the two members of the set that describe
    /// an INSTRUMENT rather than the engine, so they sit with the instruments.
    /// </summary>
    private static List<string> XlsStandbyVariationDisplay() => new()
    {
        "DA40_XLS_VAR_AIR",
        "DA40_XLS_VAR_ALT",
        "DA40_XLS_VAR_ALT_OFF"
    };

    private static List<string> XlsOilCoolerDisplay() => new()
    {
        "DA40_XLS_OIL_COOLER_TEMP",
        "DA40_XLS_OIL_THERMOSTAT"
    };

    /// <summary>
    /// The damage the XLS accumulates outside the cylinders. ⚠️ The red box's own stored
    /// values (DAMAGE_REDBOX_ITS / FAC / LOP / ROP) are deliberately NOT here: ITS holds
    /// its last value once the box closes — 19.7 with the engine stopped — so a row would
    /// report a box that shut minutes ago. MSFSBA recomputes the box from its inputs.
    /// </summary>
    private static List<string> XlsDamageDetailDisplay() => new()
    {
        "DA40_XLS_OIL_DAMAGE",
        "DA40_XLS_OIL_HEALTH",
        "DA40_XLS_DUST_DAMAGE"
    };

    // ==================================================================================
    // Helpers. Every one of these is a READOUT — nothing on this page is settable.
    // ==================================================================================

    private static void XlsNum(Dictionary<string, SimVarDefinition> v, string key,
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
            Format = "F3"
        };
    }

    private static void XlsRpm(Dictionary<string, SimVarDefinition> v, string key,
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
            Format = "F0"
        };
    }

    private static void XlsGram(Dictionary<string, SimVarDefinition> v, string key,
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
            Format = "F2"
        };
    }

    private static void XlsCelsius(Dictionary<string, SimVarDefinition> v, string key,
        string lvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = lvar,
            DisplayName = display,
            Type = SimVarType.LVar,
            Units = "celsius",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F0"
        };
    }

    /// <summary>
    /// A described flag. Silent by design: these are states a pilot looks up while working
    /// a start, not ones that should interrupt them.
    /// </summary>
    private static void XlsBool(Dictionary<string, SimVarDefinition> v, string key,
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
            Format = "F0",
            ValueDescriptions = new Dictionary<double, string> { [0] = "No", [1] = "Yes" }
        };
    }
}
