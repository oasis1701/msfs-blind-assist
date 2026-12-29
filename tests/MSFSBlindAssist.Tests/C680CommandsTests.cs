using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Every C680 write the audit corrected, pinned as the calculator string the cockpit's own click
/// code runs (measured live 2026-09-27 on the Sovereign+, engines running), and the MSFS 2020 forms
/// measured live there on 2026-12-05 (package 1.0.7), where the B: input events do nothing.
/// </summary>
public class C680CommandsTests
{
    private const C680Sim Fs2024 = C680Sim.Fs2024;
    private const C680Sim Fs2020 = C680Sim.Fs2020;

    [Fact]
    public void UnknownKeysProduceNoCommand()
    {
        Assert.Empty(C680Commands.For("C680_NOT_A_KEY", 1, Fs2024));
        Assert.Empty(C680Commands.For("C680_NOT_A_KEY", 1, Fs2020));
    }

    [Theory]
    [InlineData(Fs2024)]
    [InlineData(Fs2020)]
    public void TheYokeDisconnectIsHeldPastThePluginsOwnHalfSecond(C680Sim sim)
    {
        var release = C680Commands.For("C680_AP_DISC", 1, sim).Last();
        Assert.Equal("0 (>L:SW_SOV_AUTOPILOT_Push_Disconnect_1_Pressed)", release.Code);
        Assert.True(release.AfterMs > 500);
    }

    [Fact]
    public void RunTogglesOnlyWhenTheRunInputSaysStopped()
        => Assert.Equal("(L:SW_SOV_ENGINE_RUN:1, Bool) ! if{ (>B:FUEL_RunStop_1_Toggle) }",
                        C680Commands.For("C680_RUN_L", 1, Fs2024).Single().Code);

    [Fact]
    public void StopTogglesOnlyWhenTheRunInputSaysRunning()
        => Assert.Equal("(L:SW_SOV_ENGINE_RUN:2, Bool) if{ (>B:FUEL_RunStop_2_Toggle) }",
                        C680Commands.For("C680_RUN_R", 0, Fs2024).Single().Code);

    [Fact]
    public void RunStopNeverGatesOnTheFuelValve()
        => Assert.DoesNotContain("FUEL VALVE", C680Commands.For("C680_RUN_L", 1, Fs2024).Single().Code);

    [Fact]
    public void ReverseIsANegativeThrottleSetNeverADecrement()
    {
        Assert.DoesNotContain(C680Commands.For("C680_REV_L", 2, Fs2024), c => c.Code.Contains("DECR"));
        Assert.Equal("-4915 (>K:THROTTLE1_SET)", C680Commands.For("C680_REV_L", 2, Fs2024).Single().Code);
        Assert.Equal("-1638 (>K:THROTTLE1_SET)", C680Commands.For("C680_REV_L", 1, Fs2024).Single().Code);
        Assert.Equal("0 (>K:THROTTLE2_SET)", C680Commands.For("C680_REV_R", 0, Fs2024).Single().Code);
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(-3.0, 0)]
    [InlineData(40.0, 0)]
    [InlineData(-10.0, 1)]
    [InlineData(-19.9, 1)]
    [InlineData(-20.0, 2)]
    [InlineData(-30.0, 2)]
    public void ReverserPositionIsReadFromTheSignedLever(double leverPercent, double expectedKey)
        => Assert.Equal(expectedKey, C680Commands.ReverserKey(leverPercent));

    // A squawk is four octal digits: 1289 is refused and nothing is sent, never another code.
    [Theory]
    [InlineData(1200.0, "4608 (>K:XPNDR_SET)")]   // 0x1200
    [InlineData(7777.0, "30583 (>K:XPNDR_SET)")]  // 0x7777
    [InlineData(0.0, "0 (>K:XPNDR_SET)")]
    public void AValidSquawkIsSentAsItsBcd(double typed, string code)
    {
        Assert.Null(C680Commands.SquawkRefusal(typed));
        Assert.Equal(code, C680Commands.For("C680_XPDR_SET", typed, Fs2024).Single().Code);
    }

    [Theory]
    [InlineData(1289.0)]
    [InlineData(8000.0)]
    [InlineData(7778.0)]
    [InlineData(-1.0)]
    [InlineData(1200.5)]
    [InlineData(double.NaN)]
    public void ASquawkWithANonOctalDigitIsRefusedAndNeverSent(double typed)
    {
        Assert.Equal("Squawk codes use the digits 0 to 7: enter 0000 to 7777", C680Commands.SquawkRefusal(typed));
        Assert.Empty(C680Commands.For("C680_XPDR_SET", typed, Fs2024));
    }

    [Fact]
    public void StarterDisengageWritesTheLVarThePluginReads()
    {
        var code = string.Join(" ", C680Commands.For("C680_STARTER_DISENG", 1, Fs2024).Select(c => c.Code));
        Assert.Contains("(>B:ENGINE_Starter_Disengage_Push)", code);
        Assert.Contains("1 (>L:SW_SOV_STARTER_DISENGAGE, bool)", code);
    }

    [Fact]
    public void PerLeverThrustIsAScaledThrottleSet()
    {
        Assert.Equal("8192 (>K:THROTTLE1_SET)", C680Commands.For("C680_THR_L_SET", 50, Fs2024).Single().Code);
        Assert.Equal("16384 (>K:THROTTLE2_SET)", C680Commands.For("C680_THR_R_SET", 150, Fs2024).Single().Code);
        Assert.Equal("0 (>K:THROTTLE2_SET)", C680Commands.For("C680_THR_R_SET", -20, Fs2024).Single().Code);
    }

    // ---- Electrical (Task 2)

    [Theory]
    [InlineData(0, "0 (>B:ELECTRICAL_Battery_STBY_3_Set)")]
    [InlineData(1, "1 (>B:ELECTRICAL_Battery_STBY_3_Set)")]
    [InlineData(2, "2 (>B:ELECTRICAL_Battery_STBY_3_Set)")]
    public void StandbyPowerIsTheThreePositionSwitch(double position, string code)
    {
        var c = C680Commands.For("C680_STBY_PWR", position, Fs2024).Single();
        Assert.Equal(code, c.Code);
    }

    [Theory]
    [InlineData("C680_GEN_L", 0, "(>B:ELECTRICAL_Alternator_1_On)")]
    [InlineData("C680_GEN_L", 1, "(>B:ELECTRICAL_Alternator_1_Off)")]
    [InlineData("C680_GEN_L", 2, "(>B:ELECTRICAL_Alternator_1_Reset)")]
    [InlineData("C680_GEN_R", 0, "(>B:ELECTRICAL_Alternator_2_On)")]
    [InlineData("C680_GEN_R", 2, "(>B:ELECTRICAL_Alternator_2_Reset)")]
    public void GeneratorsMoveTheCockpitSwitchNotTheBusLine(string key, double position, string code)
    {
        var c = C680Commands.For(key, position, Fs2024).Single();
        Assert.Equal(code, c.Code);
    }

    [Fact]
    public void ApuGeneratorIsTheThreePositionSwitch()
    {
        Assert.Equal("0 (>B:ELECTRICAL_APU_Generator_1_Set)", C680Commands.For("C680_APU_GEN", 0, Fs2024).Single().Code);
        Assert.Equal("2 (>B:ELECTRICAL_APU_Generator_1_Set)", C680Commands.For("C680_APU_GEN", 2, Fs2024).Single().Code);
    }

    [Fact]
    public void CabinInternetTogglesItsCircuitOnlyWhenItDisagrees()
    {
        Assert.Equal("(A:CIRCUIT SWITCH ON:'ATG_4000_BROADBAND_UT580'_n, Bool) 0 == if{ 'ATG_4000_BROADBAND_UT580'_n (>K:ELECTRICAL_CIRCUIT_TOGGLE) }",
                     C680Commands.For("C680_CABIN_INTERNET", 1, Fs2024).Single().Code);
        Assert.Equal("(A:CIRCUIT SWITCH ON:'ATG_4000_BROADBAND_UT580'_n, Bool) 1 == if{ 'ATG_4000_BROADBAND_UT580'_n (>K:ELECTRICAL_CIRCUIT_TOGGLE) }",
                     C680Commands.For("C680_CABIN_INTERNET", 0, Fs2024).Single().Code);
    }

    [Theory]
    [InlineData("C680_GEN_L", true)]
    [InlineData("C680_GEN_R", true)]
    [InlineData("C680_APU_GEN", true)]
    [InlineData("C680_STBY_PWR", false)]
    public void ResetPositionsSpringBackToOff(string key, bool springs)
        => Assert.Equal(springs, C680Commands.SpringsFromResetToOff(key));

    // ---- MSFS 2024: the forms measured there, byte for byte (2026-09-27)

    [Theory]
    [InlineData("C680_STARTER_L", 1, "(>B:ENGINE_Starter_1_On)")]
    [InlineData("C680_STARTER_R", 1, "(>B:ENGINE_Starter_2_On)")]
    [InlineData("C680_RUN_L", 1, "(L:SW_SOV_ENGINE_RUN:1, Bool) ! if{ (>B:FUEL_RunStop_1_Toggle) }")]
    [InlineData("C680_RUN_L", 0, "(L:SW_SOV_ENGINE_RUN:1, Bool) if{ (>B:FUEL_RunStop_1_Toggle) }")]
    [InlineData("C680_RUN_R", 1, "(L:SW_SOV_ENGINE_RUN:2, Bool) ! if{ (>B:FUEL_RunStop_2_Toggle) }")]
    [InlineData("C680_STBY_PWR", 2, "2 (>B:ELECTRICAL_Battery_STBY_3_Set)")]
    [InlineData("C680_GEN_R", 1, "(>B:ELECTRICAL_Alternator_2_Off)")]
    [InlineData("C680_APU_GEN", 1, "1 (>B:ELECTRICAL_APU_Generator_1_Set)")]
    public void Msfs2024KeepsItsMeasuredCommands(string key, double value, string code)
    {
        var c = C680Commands.For(key, value, Fs2024).Single();
        Assert.Equal(code, c.Code);
    }

    [Fact]
    public void Msfs2024StarterDisengageKeepsBothWrites()
        => Assert.Equal(new[] { "(>B:ENGINE_Starter_Disengage_Push)", "1 (>L:SW_SOV_STARTER_DISENGAGE, bool)" },
                        C680Commands.For("C680_STARTER_DISENG", 1, Fs2024).Select(c => c.Code));

    // ---- MSFS 2020: what each input event's own code runs (2026-12-05, C680-FINDINGS sim2020-commands)

    [Theory]
    [InlineData(0, "(A:ELECTRICAL MASTER BATTERY:3, bool) ! if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 0 (>L:XMLVAR_BatterySTBY_SwitchState)")]
    [InlineData(1, "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 1 (>L:XMLVAR_BatterySTBY_SwitchState)")]
    [InlineData(2, "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 1 (>L:XMLVAR_STBYBattery_Test) 2 (>L:XMLVAR_BatterySTBY_SwitchState)")]
    public void Msfs2020StandbyPowerIsTheTemplatesCodeAndPosition(double position, string code)
        => AssertOne(code, C680Commands.For("C680_STBY_PWR", position, Fs2020));

    [Theory]
    [InlineData("C680_GEN_L", 0, "1 1 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_L", 1, "1 0 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_L", 2, "1 0 (>K:2:ALTERNATOR_SET)")]   // RESET sends OFF's code, as the cockpit does
    [InlineData("C680_GEN_R", 0, "2 1 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_R", 1, "2 0 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_APU_GEN", 0, "3 1 (>K:2:APU_GENERATOR_SWITCH_SET)")]
    [InlineData("C680_APU_GEN", 1, "3 0 (>K:2:APU_GENERATOR_SWITCH_SET)")]
    [InlineData("C680_APU_GEN", 2, "3 0 (>K:2:APU_GENERATOR_SWITCH_SET)")]
    public void Msfs2020GeneratorSwitchesAreAbsoluteSets(string key, double position, string code)
        => AssertOne(code, C680Commands.For(key, position, Fs2020));

    // The 2020-only controls read the line (1 on line): a pick of On line switches the generator on.
    [Theory]
    [InlineData("C680_GEN_L_FS2020", 1, "1 1 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_L_FS2020", 0, "1 0 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_R_FS2020", 1, "2 1 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_GEN_R_FS2020", 0, "2 0 (>K:2:ALTERNATOR_SET)")]
    [InlineData("C680_APU_GEN_FS2020", 1, "3 1 (>K:2:APU_GENERATOR_SWITCH_SET)")]
    [InlineData("C680_APU_GEN_FS2020", 0, "3 0 (>K:2:APU_GENERATOR_SWITCH_SET)")]
    public void Msfs2020LineControlsSwitchTheGenerator(string key, double value, string code)
    {
        AssertOne(code, C680Commands.For(key, value, Fs2020));
        // A 2020-only control has its 2020 command even while the simulator is not yet known (read as 2024).
        AssertOne(code, C680Commands.For(key, value, Fs2024));
    }

    [Theory]
    [InlineData("C680_STARTER_L", "(A:GENERAL ENG STARTER:1, Bool) ! if{ (>K:TOGGLE_STARTER1) }")]
    [InlineData("C680_STARTER_R", "(A:GENERAL ENG STARTER:2, Bool) ! if{ (>K:TOGGLE_STARTER2) }")]
    public void Msfs2020StarterTogglesOnlyAStoppedStarter(string key, string code)
        => AssertOne(code, C680Commands.For(key, 1, Fs2020));

    [Theory]
    [InlineData("C680_RUN_L", 1, "16384 (>K:MIXTURE1_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET1)")]
    [InlineData("C680_RUN_L", 0, "0 (>K:MIXTURE1_SET) 0 (>K:TURBINE_IGNITION_SWITCH_SET1)")]
    [InlineData("C680_RUN_R", 1, "16384 (>K:MIXTURE2_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET2)")]
    [InlineData("C680_RUN_R", 0, "0 (>K:MIXTURE2_SET) 0 (>K:TURBINE_IGNITION_SWITCH_SET2)")]
    [InlineData("C680_RUN_L_FS2020", 1, "16384 (>K:MIXTURE1_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET1)")]
    [InlineData("C680_RUN_R_FS2020", 0, "0 (>K:MIXTURE2_SET) 0 (>K:TURBINE_IGNITION_SWITCH_SET2)")]
    public void Msfs2020RunStopIsTheIgnitionSetNeverGatedOnTheMixture(string key, double value, string code)
    {
        var commands = C680Commands.For(key, value, Fs2020);
        AssertOne(code, commands);
        Assert.DoesNotContain("LEVER POSITION", commands.Single().Code);
    }

    [Fact]
    public void Msfs2020StarterDisengageTogglesOnlyARunningStarter()
        => AssertOne("(A:GENERAL ENG STARTER:1, Bool) if{ (>K:TOGGLE_STARTER1) } (A:GENERAL ENG STARTER:2, Bool) if{ (>K:TOGGLE_STARTER2) } 1 (>L:SW_SOV_STARTER_DISENGAGE, bool)",
                        C680Commands.For("C680_STARTER_DISENG", 1, Fs2020));

    [Theory]
    [InlineData("C680_STBY_PWR")]
    [InlineData("C680_GEN_L")]
    [InlineData("C680_APU_GEN")]
    [InlineData("C680_STARTER_L")]
    [InlineData("C680_RUN_R")]
    [InlineData("C680_STARTER_DISENG")]
    public void Msfs2020SendsNoInputEvent(string key)
    {
        foreach (var value in new[] { 0.0, 1.0, 2.0 })
            Assert.DoesNotContain(C680Commands.For(key, value, Fs2020), c => c.Code.Contains("B:"));
    }

    [Theory]
    [InlineData("C680_KNOB_GTC_MFD", 40)]
    [InlineData("C680_GEAR", 1)]
    [InlineData("C680_TRIM_PITCH_SET", 30)]
    [InlineData("C680_CRS1_INC", 1)]
    public void ControlsMeasuredOnBothSimulatorsSendTheSameCode(string key, double value)
        => Assert.Equal(C680Commands.For(key, value, Fs2024), C680Commands.For(key, value, Fs2020));

    [Fact]
    public void Msfs2020CommandsDoNotDependOnTheCulture()
    {
        var keys = new[] { "C680_STBY_PWR", "C680_GEN_L", "C680_GEN_R_FS2020", "C680_APU_GEN", "C680_STARTER_R", "C680_RUN_L", "C680_RUN_R_FS2020", "C680_STARTER_DISENG" };
        var invariant = keys.SelectMany(k => new[] { 0.0, 1.0, 2.0 }.SelectMany(v => C680Commands.For(k, v, Fs2020))).ToList();
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(invariant, keys.SelectMany(k => new[] { 0.0, 1.0, 2.0 }.SelectMany(v => C680Commands.For(k, v, Fs2020))));
            Assert.Equal("16384 (>K:MIXTURE1_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET1)", C680Commands.For("C680_RUN_L", 1, Fs2020).Single().Code);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // ---- MSFS 2020 STBY PWR closed loop (the template undid an On after a Test in 3 of 5 tries, 2026-12-05)

    [Theory]
    [InlineData(0, 0.0, 1.0, true)]     // On: switch 0, battery 3 closed
    [InlineData(0, 1.0, 1.0, false)]    // battery toggled on, position stayed Off: the measured failure
    [InlineData(0, 0.0, 0.0, false)]
    [InlineData(1, 1.0, 0.0, true)]     // Off: switch 1, battery 3 open
    [InlineData(1, 1.0, 1.0, false)]
    [InlineData(1, 2.0, 0.0, false)]    // still at Test
    public void StandbyPowerTookOnlyWhenSwitchAndBatteryAgree(int position, double sw, double batt, bool took)
        => Assert.Equal(took, C680StandbyPower.Took(position, sw, batt));

    [Fact]
    public void StandbyPowerUnreadIsNotTaken()
    {
        Assert.False(C680StandbyPower.Took(0, null, 1));
        Assert.False(C680StandbyPower.Took(0, 0, null));
        Assert.False(C680StandbyPower.Took(2, 2, 0));   // TEST is held, never closed-loop
    }

    [Fact]
    public void StandbyPowerResendsUntilItTakesThenGivesUp()
    {
        Assert.Equal(C680StandbyStep.Done, C680StandbyPower.After(0, 0, 1, 1));
        for (int sends = 1; sends < C680StandbyPower.MaxSends; sends++)
            Assert.Equal(C680StandbyStep.Resend, C680StandbyPower.After(0, 1, 1, sends));
        Assert.Equal(C680StandbyStep.GiveUp, C680StandbyPower.After(0, 1, 1, C680StandbyPower.MaxSends));
        Assert.Equal(C680StandbyStep.Done, C680StandbyPower.After(1, 1, 0, C680StandbyPower.MaxSends));
        Assert.InRange(C680StandbyPower.MaxSends, 2, 5);
    }

    private static void AssertOne(string code, IReadOnlyList<C680Command> commands)
    {
        var c = Assert.Single(commands);
        Assert.Equal(code, c.Code);
    }
}
