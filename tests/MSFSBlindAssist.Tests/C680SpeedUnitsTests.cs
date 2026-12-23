using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Hotkeys;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Speed Units (owner, 2026-12-10, after the Fenix's SPD/MACH): a button that flips the autopilot's knots/Mach flag, its
/// row the confirmation, a line when a press did not change them (they change on the ground and in flight); and a typed speed taken
/// only in the units in use, never switched for the pilot.
/// </summary>
public class C680SpeedUnitsTests
{
    private static readonly SkywardC680Definition Def = new();

    [Fact]
    public void TheButtonFlipsTheFlagFromItsOwnStateByTheStockOnAndOffEvents()
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.Equal("(A:AUTOPILOT MANAGED SPEED IN MACH, Bool) if{ (>K:AP_MANAGED_SPEED_IN_MACH_OFF) } els{ (>K:AP_MANAGED_SPEED_IN_MACH_ON) }",
                C680Commands.For(SkywardC680Definition.SpeedUnitsKey, 1, sim).Last().Code);
    }

    // In FMS speed mode the press changed nothing (live 2026-12-23): Manual first, then the flip, as the typed target.
    [Fact]
    public void TheButtonSwitchesTheSpeedSourceToManualBeforeItFlipsTheUnits()
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
        {
            var press = C680Commands.For(SkywardC680Definition.SpeedUnitsKey, 1, sim);
            var typed = C680Commands.For("C680_AP_SPD_SET", 250, sim);
            Assert.Equal(2, press.Count);
            Assert.Equal(typed[0].Code, press[0].Code);          // the same Manual write the typed target sends first
            Assert.Equal(typed[1].AfterMs, press[1].AfterMs);    // and the same wait before the second
        }
    }

    [Fact]
    public void TheButtonIsOnTheAutopilotPanelAndInTheSpeedWindowAndItsRowSpeaks()
    {
        var vars = Def.GetVariables();
        Assert.True(vars[SkywardC680Definition.SpeedUnitsKey].RenderAsButton);
        Assert.True(vars[SkywardC680Definition.SpeedUnitsRowKey].IsAnnounced);
        Assert.Contains(SkywardC680Definition.SpeedUnitsKey, Def.GetPanelControls().Values.SelectMany(p => p));
        var button = C680ModeButtons.ForTargetWindow(HotkeyAction.FCUSetSpeed).Single(b => b.Key == SkywardC680Definition.SpeedUnitsKey);
        Assert.Equal(SkywardC680Definition.SpeedUnitsRowKey, button.StateRow);
        Assert.False(button.Toggle);
        // CORE-7: the press says nothing of its own while the row speaks the change.
        Assert.Null(Def.PressConfirmation(SkywardC680Definition.SpeedUnitsKey, 1, _ => true));
    }

    [Theory]
    [InlineData(250, false, null)]
    [InlineData(0.78, true, null)]
    [InlineData(250, null, null)]       // units unread: either range is taken
    [InlineData(0.78, null, null)]
    // The range is the G5000 selector's own clamp, measured 2026-12-10: 80 to 324 knots, Mach 0.20 to 0.80.
    [InlineData(80, false, null)]
    [InlineData(324, false, null)]
    [InlineData(0.20, true, null)]
    [InlineData(0.80, true, null)]
    [InlineData(250, true, "Speed units are Mach: enter a Mach number, 0.20 to 0.80 Mach, or change Speed Units first")]
    [InlineData(0.78, false, "Speed units are knots: enter 80 to 324 knots, or change Speed Units first")]
    [InlineData(325, false, "Enter 80 to 324 knots")]
    [InlineData(79, false, "Enter 80 to 324 knots")]
    [InlineData(0.81, true, "Enter 0.20 to 0.80 Mach")]
    [InlineData(0.19, true, "Enter 0.20 to 0.80 Mach")]
    [InlineData(400, null, "Enter 80 to 324 knots or 0.20 to 0.80 Mach")]
    [InlineData(double.NaN, true, "Enter 0.20 to 0.80 Mach")]
    public void ATypedSpeedIsTakenOnlyInTheUnitsInUseAndInRange(double typed, bool? unitsMach, string? refusal)
    {
        foreach (string culture in new[] { "de-DE", "sv-SE" })
            Assert.Equal(refusal, TestCulture.Run(culture, () => SkywardC680Definition.SpeedEntryRefusal(typed, unitsMach)));
    }

    [Theory]
    [InlineData(0.0, 1.0, null)]   // changed: the row said it
    [InlineData(1.0, 0.0, null)]
    [InlineData(0.0, 0.0, "Speed units did not change: still knots")]   // no claim of why: they change on the ground too
    [InlineData(1.0, 1.0, "Speed units did not change: still Mach")]
    [InlineData(null, 0.0, null)]  // unread: nothing to judge
    public void APressTheAircraftDidNotTakeSaysSo(double? before, double? after, string? line)
        => Assert.Equal(line, SkywardC680Definition.SpeedUnitsUnchangedLine(before, after));
}
