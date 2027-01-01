using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="SimVarDefinition.PanelLabel"/> is the A350's alone (D5): every other aircraft's panel shows its
/// <see cref="SimVarDefinition.DisplayName"/> exactly as before.
/// </summary>
public class PanelLabelTests
{
    [Fact]
    public void Without_a_panel_label_the_display_name_is_the_label()
    {
        var def = new SimVarDefinition { DisplayName = "Captain ND mode" };
        Assert.Null(def.PanelLabel);
        Assert.Equal("Captain ND mode", def.LabelInPanel);
        def.PanelLabel = "ND mode";
        Assert.Equal("ND mode", def.LabelInPanel);
        Assert.Equal("Captain ND mode", def.DisplayName);
    }

    public static IEnumerable<object[]> OtherAircraft() =>
        ComboLabelCollapseTests.AllAircraft().Where(a => a[0] is not IniBuildsA350Definition);

    [Theory]
    [MemberData(nameof(OtherAircraft))]
    public void No_other_aircraft_sets_a_panel_label(IAircraftDefinition aircraft)
    {
        var labelled = aircraft.GetVariables().Where(v => v.Value.PanelLabel != null).Select(v => v.Key).ToList();
        Assert.True(labelled.Count == 0, $"{aircraft.AircraftCode} sets a panel label on {string.Join(", ", labelled)}");
    }
}
