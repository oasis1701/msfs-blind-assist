using System.Collections.Generic;
using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ A control that takes a number must have "_SET" in its key, or it silently becomes a bare
/// button and the number can never be typed.
///
/// MainForm.PanelBuilder picks the widget in this order: RenderAsButton -> button;
/// RenderAsReadOnlyStatus + units -> read-only box; two or more ValueDescriptions -> combo;
/// key CONTAINS "_SET" -> text box plus a Set button. A control matching none of those falls
/// through to a plain button, which fires the setter with no value the pilot chose. A typed
/// gallon load keyed "..._LOAD", for example, would render as a button and could not be entered.
/// </summary>
public class CowsDA40ControlRenderingTests
{
    private static IEnumerable<(string Key, MSFSBlindAssist.SimConnect.SimVarDefinition Def)>
        ControlsOf(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        var vars = def.GetVariables();
        foreach (var panel in def.GetPanelControls())
            foreach (string key in panel.Value)
                if (vars.TryGetValue(key, out var d))
                    yield return (key, d);
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryPanelControlRendersAsSomethingAPilotCanOperate(DA40Variant variant)
    {
        var broken = new List<string>();

        foreach (var (key, d) in ControlsOf(variant))
        {
            bool button = d.RenderAsButton;
            bool readOnly = d.RenderAsReadOnlyStatus && !string.IsNullOrEmpty(d.Units);
            bool combo = d.ValueDescriptions != null && d.ValueDescriptions.Count >= 2;
            bool typed = key.Contains("_SET");

            if (!button && !readOnly && !combo && !typed)
                broken.Add(key);
        }

        Assert.True(broken.Count == 0,
            "These panel controls match no widget rule, so MainForm falls through to a bare " +
            "button and the value can never be entered: " + string.Join(", ", broken.Distinct()));
    }
}
