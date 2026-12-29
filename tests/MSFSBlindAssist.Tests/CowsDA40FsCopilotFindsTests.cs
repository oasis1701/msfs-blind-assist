using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The readouts whose variables come from FS Copilot's own COWS_DA40NG.yaml, a third-party
/// inventory of this airframe (DA40-17).
///
/// Diffing it against the variables this definition binds covers what the interaction-surface
/// audit cannot: that audit enumerates clickable components, and none of these is a control -
/// they are things the aeroplane computes and shows. A shared-cockpit sync tool has to enumerate
/// exactly that state or the two aircraft drift apart.
///
/// ⚠️ Read a variable live before defining it from a third-party file: its name there is a claim,
/// not evidence. All of these were.
/// </summary>
public class CowsDA40FsCopilotFindsTests
{
    [Theory]
    [InlineData("DA40_G1000_MINIMUMS", "COWS_MINIMUMS_ALTITUDE")]
    [InlineData("DA40_FUEL_TOTALISER_REM", "FUEL_TOTALISER_REM")]
    [InlineData("DA40_FUEL_TOTALISER_USED", "FUEL_TOTALISER_USE")]
    [InlineData("DA40_PITOT_TEMP", "PITOT_TEMP")]
    [InlineData("DA40_ELEC_BATT_ECU_CAPACITY", "ELEC_BATT_ECU_CAPACITY")]
    [InlineData("DA40_AP_POWERED", "AFCS_POWER")]
    public void EachFindIsBoundAsAnLVarReadInRawNumbers(string key, string lvar)
    {
        // ⚠️ Units must stay "number" (DA40S-3). An L:var registered with a converting unit makes
        // SimConnect convert from its own base unit and return garbage. The word a pilot hears
        // comes from the display override instead.
        var d = new CowsDA40Definition(DA40Variant.NG).GetVariables()[key];
        Assert.Equal(lvar, d.Name);
        Assert.Equal(MSFSBlindAssist.SimConnect.SimVarType.LVar, d.Type);
        Assert.Equal("number", d.Units);
    }

    [Fact]
    public void TheNumericFindsAreSilentAndEarnNoMuteRow()
    {
        // Numbers are silent by the house rule, and a row that silences nothing must not
        // earn a Ctrl+M checkbox.
        var vars = new CowsDA40Definition(DA40Variant.NG).GetVariables();
        foreach (string key in new[]
        {
            "DA40_G1000_MINIMUMS", "DA40_FUEL_TOTALISER_REM",
            "DA40_PITOT_TEMP", "DA40_ELEC_BATT_ECU_CAPACITY", "DA40_AP_POWERED"
        })
        {
            Assert.False(vars[key].IsAnnounced, $"{key} must not announce");
            Assert.True(vars[key].ExcludeFromMonitorManager, $"{key} must not earn a mute row");
        }
    }

    [Fact]
    public void EachFindIsReachableOnAPanelOrItIsDead()
    {
        // A readout in no panel is never requested and its decoder never runs.
        var def = new CowsDA40Definition(DA40Variant.NG);
        var all = new System.Collections.Generic.HashSet<string>();
        foreach (var p in def.GetPanelDisplayVariables()) all.UnionWith(p.Value);

        foreach (string key in new[]
        {
            "DA40_G1000_MINIMUMS", "DA40_FUEL_TOTALISER_REM", "DA40_FUEL_TOTALISER_USED",
            "DA40_PITOT_TEMP",
            "DA40_ELEC_BATT_ECU_CAPACITY", "DA40_ELEC_BATT_SURF", "DA40_AP_POWERED"
        })
            Assert.Contains(key, all);
    }

    [Fact]
    public void TheXlsDoesNotClaimTheNgOnlyReadings()
    {
        // ⚠️ The totaliser was measured on the NG. The XLS is a different engine with a different
        // fuel system and its own YAML, so never claim a reading on it that was only measured on
        // the NG.
        var def = new CowsDA40Definition(DA40Variant.XLS);
        var all = new System.Collections.Generic.HashSet<string>();
        foreach (var p in def.GetPanelDisplayVariables()) all.UnionWith(p.Value);

        Assert.DoesNotContain("DA40_FUEL_TOTALISER_REM", all);

        // PITOT_TEMP is there on the evidence of the package rather than a measurement: both
        // airframes have the pitot temperature model, and the PTC heater (PITOT_WATT) is written
        // on both — CowsDA40PackagePresenceTests
        // holds the XLS to its own package.
        Assert.Contains("DA40_PITOT_TEMP", all);

        // The shared halves do appear: the main battery's surface charge, the GFC 700.
        Assert.Contains("DA40_ELEC_BATT_SURF", all);
        Assert.Contains("DA40_AP_POWERED", all);

        // ⚠️ The ECU battery does not: the XLS has no ECU, so no ECU battery, and the variable is
        // absent from its package, so a row would read 0 for ever. Whole-name search of each
        // variant's own package is the evidence (CowsDA40PackagePresenceTests).
        Assert.DoesNotContain("DA40_ELEC_BATT_ECU_CAPACITY", all);
    }

    [Theory]
    // Minimums unset is a real answer and must not read as a bare "0 feet".
    [InlineData("DA40_G1000_MINIMUMS", 0, "Not set")]
    [InlineData("DA40_G1000_MINIMUMS", 250, "250 feet")]
    [InlineData("DA40_FUEL_TOTALISER_REM", 37.3, "37.3 gallons")]
    [InlineData("DA40_PITOT_TEMP", 29.9, "30 degrees C")]
    // A bool the model stores as a number, named as a state rather than a figure.
    [InlineData("DA40_AP_POWERED", 0, "Not powered")]
    [InlineData("DA40_AP_POWERED", 1, "Powered")]
    public void TheUnitAPilotHearsComesFromTheOverride(string key, double value, string expected)
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        Assert.True(def.TryGetDisplayOverride(key, value, out string text));
        Assert.Equal(expected, text);
    }
    [Fact]
    public void TheEngineMasterIsTheSwitchAndTheAlternatorIsItsOwnRow()
    {
        // The model's master is the stock master-switch template; COWS connects the
        // alternator behind it only above 17 V on the ECU bus, so a master row reading the
        // alternator would say "Engine Master: Off" and "On" on every start (DA40E-15).
        var vars = new CowsDA40Definition(DA40Variant.NG).GetVariables();
        Assert.Equal("RECIP ENG ENGINE MASTER SWITCH:1", vars["DA40_START_ENGINE_MASTER"].Name);
        Assert.Equal("GENERAL ENG MASTER ALTERNATOR:1", vars["DA40_ALTERNATOR_STOCK"].Name);
        Assert.False(new CowsDA40Definition(DA40Variant.XLS).GetVariables().ContainsKey("DA40_ALTERNATOR_STOCK"));
    }
    [Theory]
    // The master off in cruise: the RPM falls to 0 while the combustion flag stays up (DA40E-16).
    [InlineData(true, 0.0, false)]
    [InlineData(true, 150.0, false)]
    // Cranking speed is not running.
    [InlineData(false, 300.0, false)]
    [InlineData(false, 695.0, true)]
    // In the gap the state holds.
    [InlineData(true, 300.0, true)]
    // After an in-flight reposition the flag read 0 for 2.5 minutes at 2,000-2,300 RPM with the
    // engine making power (measured), so the flag decides nothing.
    [InlineData(true, 2100.0, true)]
    public void TheNgRunsOnTheCrankshaftAlone(bool was, double rpm, bool running)
        => Assert.Equal(running, CowsDA40Definition.EngineRunningFrom(was, rpm));

    [Fact]
    public void TheRunningStateWaitsForTheRpm()
        => Assert.Null(CowsDA40Definition.EngineRunningFrom(null, null));
}
