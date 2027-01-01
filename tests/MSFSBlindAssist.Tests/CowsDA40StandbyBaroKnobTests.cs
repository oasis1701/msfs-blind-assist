using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The two altimeters: what they read, how they are set, and what Ctrl+B says about them.
/// </summary>
public class CowsDA40StandbyBaroKnobTests
{
    [Fact]
    public void TheBackupAltitudeIsTheStandbyNeedleAndNotTheMainAltimeter()
    {
        // ⚠️ Never the stock "INDICATED ALTITUDE": the sim drives that from the G1000's
        // subscale, so the row would report the instrument the pilot had NOT touched. Two
        // altimeters disagreeing is the entire reason the aeroplane carries a standby, and
        // the disagreement would be invisible.
        //
        // Measured live, ten clicks of the standby subscale on the ground:
        //     L:PRESSURE_ALT_INDI   67.8 -> 155.5 ft
        //     A:INDICATED ALTITUDE  47.3 ->  47.3 ft   (unchanged)
        var d = new CowsDA40Definition(DA40Variant.NG).GetVariables()["DA40_STBY_ALTITUDE"];
        Assert.Equal("PRESSURE_ALT_INDI", d.Name);
        Assert.Equal(MSFSBlindAssist.SimConnect.SimVarType.LVar, d.Type);

        // ⚠️ Its unit must stay "number" (DA40S-3). An L:var registered with a converting unit
        // makes SimConnect convert from its own base unit and return garbage. The unit a
        // pilot HEARS comes from the display override instead.
        Assert.Equal("number", d.Units);
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void BothAltimetersAreSeparatelyTunableFromThePanel(DA40Variant variant)
    {
        // Both altimeters need a panel control of their own, so that a pilot can do from the
        // panels the one thing a standby exists for: set them differently, or notice they
        // already are.
        var rows = new CowsDA40Definition(variant).GetPanelControls()["Standby Instruments"];
        Assert.Contains("DA40_G1000_BARO_SET", rows);
        Assert.Contains("DA40_STBY_ALTIMETER_SET", rows);
    }

    [Theory]
    [InlineData(DA40Variant.NG, 29.92, "29.92")]
    [InlineData(DA40Variant.XLS, 30.05, "30.05")]
    public void TheAltimeterBoxIsFilledWithTheSettingToTheHundredth(DA40Variant variant, double inHg, string expected)
    {
        // Enter on the untouched box sends its text back, so "30" would set 30.00.
        var vars = new CowsDA40Definition(variant).GetVariables();
        var box = vars["DA40_G1000_BARO_SET"];
        Assert.Equal(expected, TestCulture.Run("de-DE",
            () => box.CurrentValueText(vars[box.CurrentValueSourceKey], inHg)));
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void NeitherAltimeterCarriesStepButtonsOnThePanel(DA40Variant variant)
    {
        // ⚠️ Neither the altimeters nor the GFC 700's selected values get step-up and step-down
        // buttons, because each can be typed: stepping is what hardware does, and extra buttons
        // are clutter every pilot tabs through to reach the rows that do the work. The knob
        // feel exists on the PFD bezel keys in the display window, and the GFC 700 values are
        // also reachable by Ctrl+A / S / H / V.
        var def = new CowsDA40Definition(variant);
        var rows = def.GetPanelControls()["Standby Instruments"];
        foreach (string gone in new[]
        {
            "DA40_STBY_ALTIMETER_UP", "DA40_STBY_ALTIMETER_DN",
            "DA40_G1000_BARO_UP", "DA40_G1000_BARO_DN"
        })
        {
            Assert.DoesNotContain(gone, rows);
            Assert.False(def.GetVariables().ContainsKey(gone), $"{gone} is a dead definition");
        }

        // The GFC 700 half of the same rule.
        var ap = def.GetPanelControls()["GFC 700"];
        foreach (string gone in new[]
        {
            "DA40_AP_ALT_UP", "DA40_AP_ALT_DN", "DA40_AP_VS_UP", "DA40_AP_VS_DN",
            "DA40_AP_IAS_UP", "DA40_AP_IAS_DN", "DA40_AP_HDG_UP", "DA40_AP_HDG_DN",
            "DA40_AP_CRS_UP", "DA40_AP_CRS_DN"
        })
        {
            Assert.DoesNotContain(gone, ap);
            Assert.False(def.GetVariables().ContainsKey(gone), $"{gone} is a dead definition");
        }

        // The values themselves stay settable.
        foreach (string kept in new[]
        {
            "DA40_AP_ALT_SET", "DA40_AP_VS_SET", "DA40_AP_IAS_SET",
            "DA40_AP_HDG_SET", "DA40_AP_CRS_SET"
        })
        {
            Assert.Contains(kept, ap);
        }
    }

    [Fact]
    public void CtrlBSaysBothOnceWhenTheAltimetersAgree()
    {
        Assert.Equal("Both altimeters set, 1013 hectopascals, 29.92 inches",
            CowsDA40Definition.BaroSetPhrase(29.92, 29.92));
    }

    [Fact]
    public void CtrlBNamesEachAltimeterWhenTheyDisagree()
    {
        // ⚠️ A disagreement is named, never averaged or summarised. Two altimeters set apart
        // is either deliberate or a mistake, and both readings must be spoken for the pilot
        // to tell which - "Both altimeters set" over two different numbers would hide exactly
        // the state the standby exists to reveal.
        string said = CowsDA40Definition.BaroSetPhrase(29.92, 30.12);
        Assert.Contains("Main altimeter", said);
        Assert.Contains("29.92", said);
        Assert.Contains("Standby altimeter", said);
        Assert.Contains("30.12", said);
        Assert.DoesNotContain("Both altimeters", said);
    }

    [Fact]
    public void ARoundingDifferenceIsNotADisagreement()
    {
        // A hundredth of an inch is the knob's own detent, so anything smaller is rounding
        // rather than a real difference - and reading two nearly identical numbers back at
        // a pilot who set one value is noise.
        Assert.StartsWith("Both altimeters set",
            CowsDA40Definition.BaroSetPhrase(29.920, 29.923));
    }
}
