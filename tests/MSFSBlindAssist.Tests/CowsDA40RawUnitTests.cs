using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// No DA40 readout may SPEAK its registration unit.
///
/// ⚠️ An L:var must be registered Units = "number" (DA40S-3): it holds a raw value, and any
/// other unit makes SimConnect convert from a base unit it does not have. But that same string
/// is what the generic renderer appends, so a row without a display override of its own reads
/// "ECU battery capacity: 149.1 number". These rows carry no unit deliberately: a bare number
/// a pilot can watch fall is honest, a wrong unit is not.
/// </summary>
public class CowsDA40RawUnitTests
{
    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void NoNumericReadoutSpeaksTheWordNumber(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        var vars = def.GetVariables();

        // Readouts only: the status rows a pilot scans. A panel CONTROL renders as an edit box
        // or a combo and its unit lives in the label and the range text, not after the value -
        // DA40_G1000_BARO_SET is a write-only proxy that reads nothing at all.
        var shown = def.GetPanelDisplayVariables()
                       .SelectMany(p => p.Value)
                       .Distinct();

        foreach (string key in shown)
        {
            if (!vars.TryGetValue(key, out var d)) continue;
            if (d.Units != "number") continue;
            if (d.ValueDescriptions.Count > 0) continue;   // reads a state name, not a unit
            if (d.RenderAsButton) continue;                 // a button has no value to speak

            Assert.True(def.TryGetDisplayOverride(key, 1.0, out string text),
                $"{key} ({d.DisplayName}) is registered Units=\"number\" and has no display " +
                "override, so the panel speaks the word \"number\" after its value.");
            Assert.DoesNotContain("number", text, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
