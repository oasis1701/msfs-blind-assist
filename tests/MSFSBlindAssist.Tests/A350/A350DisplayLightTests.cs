using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The four keys beside each display unit's power key, its brightness and its contrast, up and down (live 2026-12-26: a press held
/// 100 ms moved INI_BRIGHTNESS_DU_OUTER_L by 0.05; held longer it runs on, from 1 to 0.05 in about two seconds; a key left at 1 never
/// stops). The map lists them as controls nothing can drive, so they had no row.
/// </summary>
public class A350DisplayLightTests
{
    private const string Panel = "Display Brightness";

    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());

    /// <summary>The center's units first, then the captain's, then the first officer's, as on the Display Power panel.</summary>
    [Fact]
    public void Every_display_unit_has_its_four_keys()
    {
        string[] units =
        {
            "Center lower display", "Center upper display", "Captain outer display", "Captain inner display",
            "First officer outer display", "First officer inner display",
        };
        Assert.Equal(
            units.SelectMany(u => new[] { $"{u} brightness increase", $"{u} brightness decrease", $"{u} contrast increase", $"{u} contrast decrease" }),
            Placement.RowsByPanel[Panel].Select(r => r.Name));
        Assert.All(Placement.RowsByPanel[Panel], r => Assert.Equal(A350RowAction.Press, r.Action));
    }

    [Fact]
    public void The_panel_stands_after_display_power()
    {
        var panels = Placement.Structure["Instrument"];
        Assert.Equal(panels.IndexOf("Display Power") + 1, panels.IndexOf(Panel));
    }

    /// <summary>A key is let go after its step: left down, it would run the display to dark.</summary>
    [Theory]
    [InlineData("Captain outer display brightness decrease", "AIRLINER_DISPLAY_OIS_LEFT_DOWN_BRT_Set")]
    [InlineData("First officer inner display contrast increase", "AIRLINER_DISPLAY_EFIS_RIGHT_UP_CNST_Set")]
    [InlineData("Center upper display brightness increase", "AIRLINER_DISPLAY_SD_UP_BRT_Set")]
    public void A_press_is_one_step_and_lets_the_key_go(string row, string keyEvent)
    {
        var steps = A350Levers.PressStepsFor(Placement.RowsByPanel[Panel].Single(r => r.Name == row).Control!);
        Assert.Equal(new A350Step[]
        {
            new A350CalcStep($"1 (>B:{keyEvent})"), new A350DelayStep(100), new A350CalcStep($"0 (>B:{keyEvent})"),
        }, steps);
    }

    /// <summary>Each key's label says the level it moves, of its own display unit.</summary>
    [Theory]
    [InlineData("A350_DISPLAY_OIS_LEFT_UP_BRT", "INI_BRIGHTNESS_DU_OUTER_L")]
    [InlineData("A350_DISPLAY_OIS_RIGHT_DOWN_BRT", "INI_BRIGHTNESS_DU_OUTER_R")]
    [InlineData("A350_DISPLAY_EFIS_LEFT_DOWN_CNST", "INI_CONTRAST_DU_INNER_L")]
    [InlineData("A350_DISPLAY_EFIS_RIGHT_UP_CNST", "INI_CONTRAST_DU_INNER_R")]
    [InlineData("A350_DISPLAY_PFDND_MFD_UP_BRT", "INI_BRIGHTNESS_DU_CENTER_LOWER")]
    [InlineData("A350_DISPLAY_SD_DOWN_CNST", "INI_CONTRAST_DU_CENTER_UPPER")]
    public void A_key_reads_the_level_it_moves(string row, string level)
    {
        var state = A350ButtonStates.ByRow[row];
        Assert.Equal(new[] { level }, state.Vars);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("95 percent", state.Words(new[] { 0.95 }));
            Assert.Equal("5 percent", state.Words(new[] { 0.0500000007 }));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void Every_key_has_a_row_and_a_level()
    {
        var keys = A350ControlMap.Load().Controls
            .Where(c => c.Id.StartsWith("AIRLINER_DISPLAY_", StringComparison.Ordinal) && (c.Id.EndsWith("_BRT", StringComparison.Ordinal) || c.Id.EndsWith("_CNST", StringComparison.Ordinal)))
            .Select(c => c.Key).ToList();
        Assert.Equal(24, keys.Count);
        Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), Placement.RowsByPanel[Panel].Select(r => r.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(keys, k => Assert.True(A350ButtonStates.ByRow.ContainsKey(k), k));
    }
}
