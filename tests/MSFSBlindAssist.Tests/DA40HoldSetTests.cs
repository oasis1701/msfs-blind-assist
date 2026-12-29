using System.Collections.Generic;
using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ The DA40 holds several momentary controls at once. With one hold at a time, pressing a
/// trim nudge, the gyro cage or the fuel wire during the ECU test would end the test silently.
/// </summary>
public class DA40HoldSetTests
{
    [Fact]
    public void AnotherControlDoesNotEndTheEcuTest()
    {
        var holds = new DA40HoldSet();
        bool testDone = false;
        holds.Start("ECU_TEST:1", 26_000, () => testDone = true);
        holds.Start("INPUT_TRIM_SPAD", 1_000, null);

        var (write, release, _) = holds.Tick(1_500, connected: true);

        Assert.Contains("ECU_TEST:1", write);
        Assert.Equal(new[] { "INPUT_TRIM_SPAD" }, release);
        Assert.False(testDone);
        Assert.True(holds.IsHeld("ECU_TEST:1"));
    }

    [Fact]
    public void AHoldThatRunsItsTimeCompletes()
    {
        var holds = new DA40HoldSet();
        int done = 0;
        holds.Start("ECU_TEST:1", 26_000, () => done++);

        var (_, release, complete) = holds.Tick(26_000, connected: true);
        foreach (var c in complete) c();

        Assert.Equal(new[] { "ECU_TEST:1" }, release);
        Assert.Equal(1, done);
        Assert.True(holds.IsEmpty);
    }

    [Fact]
    public void PressingTheSameControlAgainReplacesItAndTheFirstNeverCompletes()
    {
        var holds = new DA40HoldSet();
        int first = 0, second = 0;
        holds.Start("ECU_TEST:1", 26_000, () => first++);
        Assert.True(holds.Start("ECU_TEST:1", 10_000, () => second++));

        var (_, _, complete) = holds.Tick(10_000, connected: true);
        foreach (var c in complete) c();

        Assert.Equal(0, first);
        Assert.Equal(1, second);
    }

    [Fact]
    public void ADisconnectReleasesEverythingAndCompletesNothing()
    {
        var holds = new DA40HoldSet();
        int done = 0;
        holds.Start("ECU_TEST:1", 26_000, () => done++);
        holds.Start("ATT_CAGE", 700, () => done++);

        var (write, release, complete) = holds.Tick(100, connected: false);

        Assert.Empty(write);
        Assert.Equal(2, release.Count);
        Assert.Empty(complete);
        Assert.True(holds.IsEmpty);
    }

    [Fact]
    public void ReleaseAllCompletesNothing()
    {
        var holds = new DA40HoldSet();
        holds.Start("FUEL_WIRE", 1_500, () => throw new System.InvalidOperationException("must not run"));

        Assert.Equal(new List<string> { "FUEL_WIRE" }, holds.ReleaseAll());
        Assert.True(holds.IsEmpty);
    }

    [Fact]
    public void ARockerHeldOnOneVarKeepsItsDirection()
    {
        // COWS 1.2.0's trim switch is ONE variable, +1 nose up and -1 nose down, and the model
        // does not reset it — so the held value is the direction, and a press the other way
        // replaces it rather than adding a second hold.
        var holds = new DA40HoldSet();
        holds.Start("INPUT_TRIM_SPAD", 1_000, null, value: 1);
        Assert.Equal(1, holds.ValueOf("INPUT_TRIM_SPAD"));

        Assert.True(holds.Start("INPUT_TRIM_SPAD", 1_000, null, value: -1));
        var (write, _, _) = holds.Tick(500, connected: true);
        Assert.Equal(new[] { "INPUT_TRIM_SPAD" }, write);
        Assert.Equal(-1, holds.ValueOf("INPUT_TRIM_SPAD"));
    }

    [Fact]
    public void AnOrdinaryHoldIsPressedAtOne()
    {
        var holds = new DA40HoldSet();
        holds.Start("ATT_CAGE", 700, null);
        Assert.Equal(1, holds.ValueOf("ATT_CAGE"));
    }

    [Fact]
    public void AHoldCanBeExtendedButNeverShortened()
    {
        // The ECU test's hold follows the model's stages (CowsDA40Definition.EcuTestHoldUntil).
        var holds = new DA40HoldSet();
        holds.Start("ECU_TEST:1", 1_000, null);
        Assert.True(holds.ExtendTo("ECU_TEST:1", 2_000));
        Assert.True(holds.ExtendTo("ECU_TEST:1", 1_500));   // never shortened
        var (write, release, _) = holds.Tick(1_800, connected: true);
        Assert.Equal(new[] { "ECU_TEST:1" }, write);
        Assert.Empty(release);
        Assert.False(holds.ExtendTo("ATT_CAGE", 9_000));    // not held: nothing to extend
    }
}
