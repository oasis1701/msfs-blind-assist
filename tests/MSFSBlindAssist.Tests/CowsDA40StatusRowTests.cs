using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The status rows whose variable, scale or words did not match what the model does with it, each
/// checked in both variants' model XML (2026-12-30). A row that is read is trusted, so these pin the
/// variable and what is said for it.
/// </summary>
public class CowsDA40StatusRowTests
{
    private static string Row(CowsDA40Definition def, string key, double value)
    {
        if (def.TryGetDisplayOverride(key, value, out string text)) return text;
        return def.GetVariables()[key].ValueDescriptions[value];
    }

    private static string Row(DA40Variant variant, string key, double value)
        => Row(new CowsDA40Definition(variant), key, value);

    [Theory]
    [InlineData(DA40Variant.NG, "DA40_AP_POWERED", "CIRCUIT ON:37")]
    [InlineData(DA40Variant.XLS, "DA40_AP_POWERED", "CIRCUIT ON:37")]
    [InlineData(DA40Variant.NG, "DA40_ENG_FAILED", "GENERAL ENG FAILED:1")]
    [InlineData(DA40Variant.NG, "DA40_ENG_COOLANT_LEVEL", "WC_COOLANT_LVL:1")]
    [InlineData(DA40Variant.NG, "DA40_ELEC_BATT_VOLT", "ELEC_BATT_VOLT_OUT")]
    [InlineData(DA40Variant.XLS, "DA40_ELEC_BATT_VOLT", "ELEC_BATT_VOLT_OUT")]
    [InlineData(DA40Variant.NG, "DA40_ELEC_BATT_ECU_VOLT", "ELEC_BATT_ECU_VOLT_OUT")]
    [InlineData(DA40Variant.NG, "DA40_BRAKE_PRESS_L", "BRAKE_PARK:1")]
    [InlineData(DA40Variant.XLS, "DA40_BRAKE_PRESS_R", "BRAKE_PARK:2")]
    [InlineData(DA40Variant.NG, "DA40_ICE_PITOT_STATE", "PITOT_WATT")]
    [InlineData(DA40Variant.XLS, "DA40_LIGHT_LGN_STATE", "CIRCUIT ON:14")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_TXI_STATE", "CIRCUIT ON:28")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_POS_STATE", "CIRCUIT ON:27")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_STB_STATE", "STROBE_TIMMER")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_CBN1_STATE", "CIRCUIT ON:1")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_CBN2_STATE", "CIRCUIT ON:29")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_CBN3_STATE", "CIRCUIT ON:30")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_AFR", "TB_FF_MIXTURE:1")]
    public void TheRowReadsWhatItIsNamedFor(DA40Variant variant, string key, string name)
        => Assert.Equal(name, new CowsDA40Definition(variant).GetVariables()[key].Name);

    [Fact]
    public void TheModelsEngineFailureIsItsOwnLvarOutsideTheBatch()
    {
        // The stock SimVar of the same name is never raised, and a name with spaces SimConnect
        // refused would shift every later slot of the shared batch.
        var d = new CowsDA40Definition(DA40Variant.NG).GetVariables()["DA40_ENG_FAILED"];
        Assert.Equal(SimVarType.LVar, d.Type);
        Assert.True(d.ExcludeFromBatch);
        Assert.True(d.IsAnnounced);
    }

    [Theory]
    [InlineData(DA40Variant.NG, "DA40_ELEC_BATT_CAPACITY", 249.6, "250 watt hours")]
    [InlineData(DA40Variant.XLS, "DA40_ELEC_BATT_EMER_CAPACITY", 20, "20 watt hours")]
    [InlineData(DA40Variant.NG, "DA40_ENG_BLOCK_TEMP", 84.99, "85 degrees celsius")]
    [InlineData(DA40Variant.NG, "DA40_ENG_THERMOSTAT", 0.86, "86 percent")]
    [InlineData(DA40Variant.NG, "DA40_ENG_COOLANT_LEVEL", 1, "100 percent")]
    [InlineData(DA40Variant.NG, "DA40_ENG_COOLANT_LEAK_RATE", 12.3, "12.3 percent")]
    [InlineData(DA40Variant.NG, "DA40_DAMAGE_BLOCK_RAW", 4.25, "4.3 percent")]
    [InlineData(DA40Variant.NG, "DA40_STBY_GYRO_SPEED", 0.936, "94 percent")]
    // 90 minutes.
    [InlineData(DA40Variant.NG, "DA40_ECU_RUNTIME_A", 90, "1.5 hours")]
    [InlineData(DA40Variant.NG, "DA40_POWER_TARGET_RPM", 2150, "2150 rpm")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_RPM", 1010, "1010 rpm, green")]
    [InlineData(DA40Variant.XLS, "DA40_PRIME_LINE_TEMP", 41.2, "41 degrees celsius")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_PRIME_SYS_GRAM", 18.5, "18.50 grams")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_OIL_THERMOSTAT", 0.1, "10 percent")]
    // Fouling's cost: 0 is a clean plug, 0.8 the worst.
    [InlineData(DA40Variant.XLS, "DA40_XLS_FOUL_PWR_1L", 0, "0 percent")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_FOUL_PWR_4R", 0.8, "80 percent")]
    // Destroyed: a cylinder publishes 0.90 and the oil system 0.50.
    [InlineData(DA40Variant.XLS, "DA40_XLS_CYL_HEALTH_1", 1, "100 percent")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_CYL_HEALTH_3", 0.95, "50 percent")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_CYL_HEALTH_4", 0.9, "0 percent")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_OIL_HEALTH", 0.5, "0 percent")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_OIL_HEALTH", 0.75, "50 percent")]
    // Any draw at all is heating; the flash timer runs at any value but 0.
    [InlineData(DA40Variant.NG, "DA40_ICE_PITOT_STATE", 142, "Heating")]
    [InlineData(DA40Variant.NG, "DA40_ICE_PITOT_STATE", 0, "Not heating")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_STB_STATE", 0.62, "Lit")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_STB_STATE", 0, "Not lit")]
    [InlineData(DA40Variant.NG, "DA40_LIGHT_LGN_STATE", 1, "Lit")]
    // A cockpit press of AP DISC writes 1.5 and drains.
    [InlineData(DA40Variant.NG, "DA40_TRIM_INHIBITED", 1.5, "Yes, trim inhibited")]
    [InlineData(DA40Variant.NG, "DA40_TRIM_INHIBITED", 0.2, "Yes, trim inhibited")]
    [InlineData(DA40Variant.NG, "DA40_TRIM_INHIBITED", 0, "No, trim free")]
    [InlineData(DA40Variant.NG, "DA40_TRIM_RUNAWAY", -1, "YES — running nose down")]
    [InlineData(DA40Variant.NG, "DA40_TRIM_RUNAWAY", 1, "YES — running nose up")]
    [InlineData(DA40Variant.NG, "DA40_AP_FORCE_AILERON", -1, "High")]
    [InlineData(DA40Variant.NG, "DA40_AP_FORCE_ELEVATOR", 0, "Normal")]
    // The fade reaches its floor at 850 C: 1 - (850 - 400) / 500.
    [InlineData(DA40Variant.NG, "DA40_BRAKE_TEMP_L", 760, "760 degrees celsius, HOT — losing braking")]
    [InlineData(DA40Variant.NG, "DA40_BRAKE_TEMP_L", 850, "850 degrees celsius, RED — braking down to a tenth")]
    public void TheRowSaysWhatTheModelMeans(DA40Variant variant, string key, double value, string expected)
        => Assert.Equal(expected, TestCulture.Run("de-DE", () => Row(variant, key, value)));

    [Theory]
    [InlineData(1, null, true)]
    [InlineData(1, 0.45, true)]
    // The main bus dead, or the dimmer failed: the model still selects the lamp.
    [InlineData(1, 0.0, false)]
    [InlineData(0, 1.0, false)]
    public void AFlapLightNeedsPower(double selected, double? supply, bool lit)
        => Assert.Equal(lit, CowsDA40Definition.FlapLampLit(selected, supply));

    [Fact]
    public void AFlapLightGoesOutWithItsSupply()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        Assert.Equal("Lit", Row(def, "DA40_ANN_FLAP_UP", 1));
        def.ProcessSimVarUpdate("DA40_ANN_LAMP_SUPPLY", 0,
            new MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer(IntPtr.Zero));
        Assert.Equal("Off", Row(def, "DA40_ANN_FLAP_UP", 1));
    }

    [Theory]
    [InlineData(97, 97.0, 97)]
    // The pedals pressed with the parking brake off.
    [InlineData(0, 80.0, 0)]
    // A failed line: the brake latched and nothing holds.
    [InlineData(97, 0.0, 0)]
    [InlineData(100, null, 100)]
    public void ParkPressureIsWhatTheParkingBrakeHolds(double latched, double? line, double expected)
        => Assert.Equal(expected, CowsDA40Definition.ParkPressurePercent(latched, line));

    [Fact]
    public void TheAirFuelRatioIsTheWholeEnginesNotCylinderFours()
    {
        Assert.Equal("12.5 to 1", CowsDA40Definition.AirFuelRatioText(new[] { 12.0, 12.4, 12.6, 13.0 }));
        // No fuel flowing gives no ratio, and an undelivered cylinder is not one of zero.
        Assert.Equal("Not available", CowsDA40Definition.AirFuelRatioText(new[] { 12.0, 0.0, 12.6, 13.0 }));
        Assert.Equal("Not available",
            CowsDA40Definition.AirFuelRatioText(new[] { 12.0, double.PositiveInfinity, 12.6, 13.0 }));
    }

    [Theory]
    [InlineData("-0 percent", "0 percent")]
    [InlineData("-0.0 volts, green", "0.0 volts, green")]
    [InlineData("0.0 gallons, -0 litres", "0.0 gallons, 0 litres")]
    [InlineData("-0.04 bar", "-0.04 bar")]
    [InlineData("-0.5 degrees", "-0.5 degrees")]
    [InlineData("-10 volts", "-10 volts")]
    public void AZeroHasNoMinusSign(string text, string expected)
        => Assert.Equal(expected, CowsDA40Definition.WithoutMinusZero(text));

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void NoRowReadsMinusZeroSpellsRpmOrShortensCelsius(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        var minusZero = new Regex(@"(?<![\d.])-0(\.0+)?(?![\d.])");

        foreach (string key in def.GetPanelDisplayVariables().Values.SelectMany(k => k).Distinct())
        {
            foreach (double value in new[] { -0.001, 0.0, 1.0, 40.0 })
            {
                if (!def.TryGetDisplayOverride(key, value, out string text)) continue;
                Assert.DoesNotMatch(minusZero, text);
                Assert.DoesNotContain("R P M", text);
                Assert.DoesNotMatch(@"(?<!degrees )celsius|degrees C\b", text);
            }
        }
    }

    /// <summary>Figures inside the model that answer nothing a pilot asks.</summary>
    [Theory]
    [InlineData("INPUT_TRIM_AXIS")]
    [InlineData("START_GLOW_TIMER:1")]
    [InlineData("START_GLOW_TEMP:1")]
    [InlineData("FADEC_ECU_FAIL_TIME_A:1")]
    [InlineData("DAMAGE_FUEL_OSCI:1")]
    [InlineData("DAMAGE_TURBO_FRIC:1")]
    [InlineData("ELEC_BATT_SURF_VOLT")]
    public void TheModelsOwnWorkingsHaveNoRow(string name)
    {
        foreach (var variant in new[] { DA40Variant.NG, DA40Variant.XLS })
            Assert.DoesNotContain(new CowsDA40Definition(variant).GetVariables().Values, d => d.Name == name);
    }
}
