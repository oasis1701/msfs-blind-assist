using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The NG's ECU test button has two functions by the engine master (DA40E-7): on, the ECU test;
/// off, held 10 s, reset latched failures and charge the batteries. ⚠️ Each control must refuse the
/// other side. With the engine master off, the ECU Test control would read the unpowered ECU's 0 as
/// a gearbox temperature ("Not met: gearbox 0 degrees, needs 38") while the aeroplane ran the reset
/// and charged the battery.
/// </summary>
public class CowsDA40EcuButtonTests
{
    [Fact]
    public void TheTestControlRefusesWithTheEngineMasterOff()
        => Assert.Equal("Engine master is off. This button resets latched failures and charges the batteries instead.",
            CowsDA40Definition.EcuButtonRefusal(testControl: true, engineMaster: 0));

    [Fact]
    public void TheResetControlRefusesWithTheEngineMasterOn()
        => Assert.Equal("Engine master is on. This button runs the ECU test instead.",
            CowsDA40Definition.EcuButtonRefusal(testControl: false, engineMaster: 1));

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void EachRunsItsOwnFunctionOnItsOwnSide(bool testControl, double master)
        => Assert.Null(CowsDA40Definition.EcuButtonRefusal(testControl, master));

    [Fact]
    public void AnUndeliveredMasterRefusesNothing()
    {
        // Not known is not a reason to refuse: the press goes through.
        Assert.Null(CowsDA40Definition.EcuButtonRefusal(testControl: true, engineMaster: null));
        Assert.Null(CowsDA40Definition.EcuButtonRefusal(testControl: false, engineMaster: null));
    }

    // ⚠️ The initial 45 s hold fits a test that starts at once. The spin-up stage alone can take
    // 36 s (measured), which leaves the test at stage 5 when 45 s are up, and letting go then makes
    // the model reset the test. So a stage change extends the hold. The hard ceiling is for a test
    // that never finishes, and a release short of Complete says so.
    [Fact]
    public void AStageChangeExtendsTheHoldUpToTheCeiling()
    {
        const long start = 100_000;
        long until = start + CowsDA40Definition.EcuTestHoldMs;
        long now = start + 36_000;   // stage 1 after the long spin-up
        until = CowsDA40Definition.EcuTestHoldUntil(start, now, until);
        Assert.Equal(now + CowsDA40Definition.EcuTestStageGraceMs, until);

        // Never past the ceiling, however late a stage moves.
        long late = start + CowsDA40Definition.EcuTestMaxHoldMs - 1_000;
        Assert.Equal(start + CowsDA40Definition.EcuTestMaxHoldMs, CowsDA40Definition.EcuTestHoldUntil(start, late, until));

        // Never shortened: an early stage keeps the initial hold.
        Assert.Equal(start + CowsDA40Definition.EcuTestHoldMs,
            CowsDA40Definition.EcuTestHoldUntil(start, start + 1_000, start + CowsDA40Definition.EcuTestHoldMs));
    }

    [Fact]
    public void AHoldEndingShortOfCompleteSaysWhereItStopped()
        => Assert.Equal("ECU test released after 45 seconds, not complete: Spinning up, second ECU",
            CowsDA40Definition.EcuTestStoppedText(45.2, "Spinning up, second ECU"));
}
