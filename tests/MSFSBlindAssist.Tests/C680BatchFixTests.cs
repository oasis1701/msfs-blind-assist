using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>The 2026-12-06 C680 batch (rows, typed values and hotkeys, checklist readouts), pinned so it stays fixed.</summary>
public class C680BatchFixTests
{
    private static readonly SkywardC680Definition Def = new();
    private static Dictionary<string, SimVarDefinition> Vars => Def.GetVariables();

    // ---- 1. A row BA speaks shows in its own format, never "-0"

    [Theory]
    [InlineData("de-DE", -0.1, "F1", "-0.1")]
    [InlineData("sv-SE", -0.1, "F1", "-0.1")]
    [InlineData("de-DE", -4.7e-9, "F1", "0.0")]    // the trim back at zero: no "-0.0"
    [InlineData("sv-SE", -4.7e-9, "F1", "0.0")]
    [InlineData("sv-SE", -0.04, "F0", "0")]
    [InlineData("de-DE", 12, "000", "012")]
    [InlineData("sv-SE", -2.5, "F1", "-2.5")]
    public void OwnFormatKeepsTheRowsDecimalsAndDropsAMinusOnZero(string culture, double value, string format, string text)
        => Assert.Equal(text, TestCulture.Run(culture, () => SkywardC680Definition.OwnFormat(new SimVarDefinition { Format = format }, value)));

    [Theory]
    [InlineData("C680_TRIM_AIL", -0.1000000047, "-0.1")]
    [InlineData("C680_TRIM_AIL", -4.7e-9, "0.0")]
    [InlineData("C680_TRIM_RUD", 2.04, "2.0")]
    [InlineData("MON_ElevatorTrim", -0.04, "0.0")]
    [InlineData("MON_ElevatorTrim", 5.26, "5.3 nose up")]   // airborne (no ground state yet): no band
    [InlineData("C680_COM1_ACT", 118.3, "118.300")]
    [InlineData("C680_AP_HDG_BUG", 95.2, "095")]
    [InlineData("C680_AP_MACH_TGT", 0.72, "0.72")]
    public void TheStatusRowShowsWhatTheSettleSays(string key, double value, string text)
    {
        TestCulture.Run("sv-SE", () =>
        {
            Assert.True(Def.TryGetDisplayOverride(key, value, out var shown));
            Assert.Equal(text, shown);
            Assert.Equal(shown, Def.SettledText(key, value));   // the spoken line and the row: one helper
            return 0;
        });
    }

    [Theory]
    [InlineData("C680_BARO_1")]   // millibars: MainForm's list shows "1013.25 hPa" itself
    [InlineData("C680_FLAP_DEG")] // not a settled or own-format row
    public void OtherRowsKeepTheStatusListsOwnFormatting(string key)
        => Assert.False(Def.TryGetDisplayOverride(key, 1013.25, out _));

    [Fact]
    public void TheSpokenTrimNeverSaysMinusZero()
        => Assert.Equal("0.0", TestCulture.Run("de-DE", () => Def.SettledText("C680_TRIM_AIL", -4.7e-9)));

    // Review of PR 393, item 7: a typed field is pre-filled with its current value, and Enter sends the box back as it
    // stands. It held a whole number: a 3.4 trim moved to 3, 118.305 to 118, and squawk 1200 read 4608.
    [Theory]
    [InlineData("C680_TRIM_PITCH_SET", 3.4, "3.4")]
    [InlineData("C680_TRIM_PITCH_SET", -0.04, "0.0")]
    [InlineData("C680_TRIM_AIL_SET", -2.5, "-2.5")]
    [InlineData("C680_TRIM_RUD_SET", 1.5, "1.5")]
    [InlineData("C680_COM1_STBY_SET", 118.305, "118.305")]
    [InlineData("C680_NAV1_SET", 110.35, "110.35")]
    [InlineData("C680_XPDR_SET", 0x1200, "1200")]
    [InlineData("C680_XPDR_SET", 0x0420, "0420")]
    [InlineData("C680_BARO_SET", 1013.25, "1013.25")]
    [InlineData("C680_SAI_BARO_SET", 1013, "1013")]
    [InlineData("C680_THR_SET", 47.6, "47.6")]
    [InlineData("C680_AP_ALT_SET", 12000, "12000")]
    public void ATypedFieldIsPreFilledWithItsValueAsItIs(string field, double current, string text)
    {
        var def = Vars[field];
        foreach (var culture in new[] { "de-DE", "sv-SE" })
            Assert.Equal(text, TestCulture.Run(culture, () => def.CurrentValueText(Vars[def.CurrentValueSourceKey], current)));
    }

    // The aircraft with whole-number fields (the PMDG 737's altitudes, the MD-11's minimums) keep them.
    [Theory]
    [InlineData(35000, "35000")]
    [InlineData(199.7, "200")]
    public void AFieldWhoseRowSetsNoFormatIsPreFilledWithAWholeNumber(double current, string text)
    {
        Assert.Equal(text, new SimVarDefinition().CurrentValueText(new SimVarDefinition(), current));
        Assert.Equal(text, new SimVarDefinition().CurrentValueText(null, current));
    }

    // ---- 2. A PFD course the source does not hold reads "not set"

    [Theory]
    [InlineData("C680_CRS1", 3.99988e252, "not set")]   // GPS OBS VALUE before the first knob press (measured)
    [InlineData("C680_CRS2", -5, "not set")]
    [InlineData("C680_CRS1", double.NaN, "not set")]
    [InlineData("C680_CRS1", 360.5, "not set")]
    [InlineData("C680_CRS2", 12, "012")]
    [InlineData("C680_CRS1", 0, "000")]
    [InlineData("C680_CRS1", 360, "360")]
    public void ACourseRowAndItsSettleSayNotSetForNoCourse(string key, double value, string text)
    {
        foreach (var culture in new[] { "de-DE", "sv-SE" })
            TestCulture.Run(culture, () =>
            {
                Assert.True(Def.TryGetDisplayOverride(key, value, out var shown));
                Assert.Equal(text, shown);
                Assert.Equal(text, Def.SettledText(key, value));
                return 0;
            });
    }

    // ---- 4. The altimeter range is the one the simulator holds (948 to 1084 hPa, measured)

    [Theory]
    [InlineData(900, "0 (>A:KOHLSMAN SETTING STD:3, Bool) 3 15168 (>K:2:KOHLSMAN_SET)")]    // 948 x 16: the sim's floor
    [InlineData(1100, "0 (>A:KOHLSMAN SETTING STD:3, Bool) 3 17344 (>K:2:KOHLSMAN_SET)")]   // 1084 x 16: the sim's ceiling
    [InlineData(1013, "0 (>A:KOHLSMAN SETTING STD:3, Bool) 3 16208 (>K:2:KOHLSMAN_SET)")]
    [InlineData(29.92, "0 (>A:KOHLSMAN SETTING STD:3, Bool) 3 16211 (>K:2:KOHLSMAN_SET)")]  // inches, as every altimeter entry
    public void TheStandbyBaroFieldKeepsToTheSimsAltimeterRange(double typed, string code)
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.Equal(code, TestCulture.Run("sv-SE", () => C680Commands.For("C680_SAI_BARO_SET", typed, sim).Single().Code));
    }

    // ---- 5. A typed speed target: the Manual flag first, the set after the G3000 has seen it

    [Theory]
    [InlineData(250, "250 (>K:AP_SPD_VAR_SET)")]
    [InlineData(0.78, "78 (>K:AP_MACH_VAR_SET)")]
    public void ASpeedTargetSetsTheManualFlagThenTheSpeedApart(double typed, string set)
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
        {
            var commands = TestCulture.Run("de-DE", () => C680Commands.For("C680_AP_SPD_SET", typed, sim));
            Assert.Equal(new[]
            {
                new C680Command("1 (>L:XMLVAR_SpeedIsManuallySet)"),
                new C680Command(set, C680Commands.SpeedSetAfterManualMs)
            }, commands);
        }
        Assert.InRange(C680Commands.SpeedSetAfterManualMs, 300, 1000);   // past the 300 ms measured, well inside the settle grace
    }

    // ---- 6. The typed speed and V/S fields speak Ctrl+S's and Ctrl+V's words

    [Theory]
    [InlineData("de-DE", 230, "Speed set to 230 knots")]
    [InlineData("sv-SE", 0.78, "Speed set to Mach 0.78")]
    [InlineData("sv-SE", 229.6, "Speed set to 230 knots")]
    public void TheSpeedFieldSaysWhatCtrlSSays(string culture, double typed, string line)
        => Assert.Equal(line, TestCulture.Run(culture, () =>
            SkywardC680Definition.TargetSetLine(SkywardC680Definition.SpeedWhat, SkywardC680Definition.SpeedTargetWords(typed))));

    [Theory]
    [InlineData("de-DE", 200, "Speed set to 200 knots, speed source Manual")]
    [InlineData("sv-SE", 0.78, "Speed set to Mach 0.78, speed source Manual")]
    public void ASpeedTypedFromFmsSaysTheSourceSwitchInTheSameLine(string culture, double typed, string line)
        => Assert.Equal(line, TestCulture.Run(culture, () =>
            SkywardC680Definition.TargetSetLine(SkywardC680Definition.SpeedWhat, SkywardC680Definition.SpeedTargetWords(typed, switchedToManual: true))));

    [Theory]
    [InlineData("de-DE", 500, "Vertical speed set to 500 feet per minute")]
    [InlineData("sv-SE", -1480, "Vertical speed set to -1500 feet per minute")]   // a U+2212 minus under sv-SE would not be read
    [InlineData("sv-SE", -40, "Vertical speed set to 0 feet per minute")]          // never "-0"
    public void TheVerticalSpeedFieldSaysWhatCtrlVSays(string culture, double typed, string line)
        => Assert.Equal(line, TestCulture.Run(culture, () =>
            SkywardC680Definition.TargetSetLine(SkywardC680Definition.VerticalSpeedWhat, SkywardC680Definition.VerticalSpeedWords(typed))));

    [Fact]
    public void TheTypedSpeedAndVsFieldsAreTheTargetsTheirRowsSettle()
    {
        Assert.Equal("C680_AP_SPD_TGT", Vars["C680_AP_SPD_SET"].CurrentValueSourceKey);
        Assert.Equal("C680_AP_VS_TGT", Vars["C680_AP_VS_SET"].CurrentValueSourceKey);
        Assert.Contains("C680_AP_SPD_TGT", SkywardC680Definition.SettledReadoutKeys);
        Assert.Contains("C680_AP_VS_TGT", SkywardC680Definition.SettledReadoutKeys);
    }

    // ---- 7. A typed pitch trim goes a raw unit away first, so a repeat of the last set takes

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(-0.0004, -2, -1)]
    [InlineData(1, 2373, 2374)]       // degrees nose up: 16384 / 6.9 a degree ([C680-49])
    [InlineData(-5, -2848, -2849)]    // held at the 1.2 nose-down stop
    [InlineData(6.9, 16383, 16384)]
    [InlineData(10, 16383, 16384)]
    public void ATypedPitchTrimSendsANeighbourThenTheTarget(double percent, int neighbour, int target)
    {
        foreach (var culture in new[] { "sv-SE", "de-DE" })
            Assert.Equal($"{neighbour} (>K:ELEVATOR_TRIM_SET) {target} (>K:ELEVATOR_TRIM_SET)".Replace('−', '-'),
                TestCulture.Run(culture, () => C680Commands.For("C680_TRIM_PITCH_SET", percent, C680Sim.Fs2020).Single().Code));
    }

    // ---- 10. The annunciator test is the touchscreen test's output: a silent read-only row

    [Fact]
    public void TheAnnunciatorTestIsASilentReadOnlyRow()
    {
        var def = Vars["C680_TEST_ANNUN"];
        Assert.Equal("SW_SOV_TEST_ANNUNCIATOR", def.Name);
        Assert.True(def.RenderAsReadOnlyStatus);
        Assert.False(def.IsAnnounced);
        Assert.Equal("Testing", def.ValueDescriptions[1]);
        var panels = Def.GetPanelControls();
        Assert.DoesNotContain(panels.Values, keys => keys.Contains("C680_TEST_ANNUN"));
        Assert.Contains(Def.GetPanelDisplayVariables().Values, keys => keys.Contains("C680_TEST_ANNUN"));
        Assert.DoesNotContain("C680_TEST_ANNUN", C680Commands.PlainLVarKeys);
        Assert.Empty(C680Commands.For("C680_TEST_ANNUN", 1, C680Sim.Fs2020, k => Vars[k].Name));
    }

    // ---- 11. LIGHT LANDING is the fixtures, lit by LDG, RECOG or PULSE: named for what it reads

    [Fact]
    public void TheLandingLightRowNamesTheFixtures()
    {
        Assert.Equal("Landing Light Fixtures", Vars["C680_LDG_STATE"].DisplayName);
        Assert.Equal("LIGHT LANDING", Vars["C680_LDG_STATE"].Name);
        Assert.DoesNotContain(Vars.Values, d => d.DisplayName == "Landing Lights");
    }

    [Fact]
    public void TheInchesEdgesStayInsideTheHectopascalRange()
    {
        Assert.InRange(C680Commands.Hectopascals(C680Commands.AltimeterMinInHg), C680Commands.AltimeterMinHpa, C680Commands.AltimeterMaxHpa);
        Assert.InRange(C680Commands.Hectopascals(C680Commands.AltimeterMaxInHg), C680Commands.AltimeterMinHpa, C680Commands.AltimeterMaxHpa);
    }
}
