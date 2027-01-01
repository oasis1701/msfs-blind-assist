using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Ctrl+B on the C680: one entry or the Standard button sets both PFD altimeters and the standby ([C680-1]: the
/// strings are built in C680Commands). Standard is an exact state on each: the PFDs' toggle is gated on their STD flag,
/// the standby's flag is written to the pick, so a second press changes nothing.
/// </summary>
public class C680AltimeterWindowTests
{
    private static string Code(string key, double value)
        => Assert.Single(C680Commands.For(key, value, C680Sim.Fs2024)).Code;

    [Fact]
    public void Standard_sets_both_pfds_and_the_standby_to_standard_exactly()
    {
        Assert.Equal(
            "(L:XMLVAR_Baro1_ForcedToSTD, Bool) 0 == if{ 1 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "(L:XMLVAR_Baro2_ForcedToSTD, Bool) 0 == if{ 2 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "1 (>A:KOHLSMAN SETTING STD:3, Bool)",
            Code(C680Commands.AltimetersStdKey, 1));
    }

    [Fact]
    public void Standard_is_the_same_on_both_simulators()
        => Assert.Equal(Code(C680Commands.AltimetersStdKey, 1),
            Assert.Single(C680Commands.For(C680Commands.AltimetersStdKey, 1, C680Sim.Fs2020)).Code);

    [Theory]
    [InlineData(1013, "16208")]
    [InlineData(29.92, "16211")]     // 29.92 inches = 1013.21 hPa
    [InlineData(1090, "17344")]      // held to 1084
    [InlineData(940, "15168")]       // held to 948
    public void A_typed_value_leaves_standard_and_sets_all_three(double typed, string v16)
    {
        Assert.Equal(
            $"{v16} (>L:XMLVAR_Baro1_SavedPressure, Number) {v16} (>L:XMLVAR_Baro2_SavedPressure, Number) " +
            "(L:XMLVAR_Baro1_ForcedToSTD, Bool) 1 == if{ 1 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "(L:XMLVAR_Baro2_ForcedToSTD, Bool) 1 == if{ 2 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "0 (>A:KOHLSMAN SETTING STD:3, Bool) " +
            $"1 {v16} (>K:2:KOHLSMAN_SET) 2 {v16} (>K:2:KOHLSMAN_SET) 3 {v16} (>K:2:KOHLSMAN_SET)",
            Code(C680Commands.AltimetersSetKey, typed));
    }

    // The panel's "Both Baros to Standard" (and the First Officer's transition): standard is standard on both PFDs,
    // never a toggle that takes a PFD already in STD back to QNH (owner, 2026-12-10).
    [Fact]
    public void The_panel_standard_sets_both_pfds_to_standard_exactly()
        => Assert.Equal(
            "(L:XMLVAR_Baro1_ForcedToSTD, Bool) 0 == if{ 1 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "(L:XMLVAR_Baro2_ForcedToSTD, Bool) 0 == if{ 2 (>K:BAROMETRIC_STD_PRESSURE) }",
            Code("C680_BARO_STD", 1));

    // The panel's typed "Both Baros": a number is that number, off standard, held to the simulator's range.
    [Theory]
    [InlineData(1013, "16208")]
    [InlineData(1090, "17344")]
    public void The_panel_typed_baro_leaves_standard_and_sets_both_pfds(double typed, string v16)
        => Assert.Equal(
            $"{v16} (>L:XMLVAR_Baro1_SavedPressure, Number) {v16} (>L:XMLVAR_Baro2_SavedPressure, Number) " +
            "(L:XMLVAR_Baro1_ForcedToSTD, Bool) 1 == if{ 1 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "(L:XMLVAR_Baro2_ForcedToSTD, Bool) 1 == if{ 2 (>K:BAROMETRIC_STD_PRESSURE) } " +
            $"1 {v16} (>K:2:KOHLSMAN_SET) 2 {v16} (>K:2:KOHLSMAN_SET)",
            Code("C680_BARO_SET", typed));

    [Theory]
    [InlineData(1013, "1013, 29.91")]
    [InlineData(29.92, "1013, 29.92")]
    [InlineData(29.91, "1013, 29.91")]
    [InlineData(30.12, "1020, 30.12")]
    [InlineData(1100, "1084, 32.01")]
    public void A_typed_value_is_said_as_the_set_takes_it(double typed, string words)
        => Assert.Equal(words, SkywardC680Definition.AltimeterWords(typed));

    [Theory]
    [InlineData("1013", true)]
    [InlineData("29.92", true)]
    [InlineData("std", true)]
    [InlineData(" STD ", true)]
    [InlineData("1100", false)]
    [InlineData("27", false)]
    public void The_window_takes_the_simulators_range_or_std(string typed, bool valid)
        => Assert.Equal(valid, SkywardC680Definition.ValidateAltimeter(typed).isValid);

    [Fact]
    public void The_lines_are_one_each()
    {
        Assert.Equal("Altimeters set to standard",
            SkywardC680Definition.TargetSetLine(SkywardC680Definition.AltimetersWhat, SkywardC680Definition.StandardWords));
        Assert.Equal("Altimeters set to 1013, 29.91",
            SkywardC680Definition.TargetSetLine(SkywardC680Definition.AltimetersWhat, SkywardC680Definition.AltimeterWords(1013)));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Comma_cultures_change_nothing(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        string invariantSet = Code(C680Commands.AltimetersSetKey, 29.92);
        string invariantWords = SkywardC680Definition.AltimeterWords(29.92);
        string range = SkywardC680Definition.AltimeterRangeText;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(invariantSet, Code(C680Commands.AltimetersSetKey, 29.92));
            Assert.Equal(invariantWords, SkywardC680Definition.AltimeterWords(29.92));
            Assert.Contains("28.00 to 32.01 inches", range);
            Assert.True(SkywardC680Definition.ValidateAltimeter("1013").isValid);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
