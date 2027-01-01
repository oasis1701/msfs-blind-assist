using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The NG's ECU test result, from its stage and the ECUs' faults (DA40E-17). The model's own
/// ECUTEST_FAIL flags are 1 from the start of every healthy test to its end and 0 otherwise.
/// </summary>
public class DA40EcuTestResultTests
{
    private static readonly double[] HealthyRun = { 0, 0.5, 1, 2, 3, 5, 6, 7, 8, 10, 10, 0 };

    [Fact]
    public void NothingHasAResultBeforeATest()
    {
        var r = new DA40EcuTestResult();
        r.NoteStage(0, 0);
        Assert.Equal((EcuTestOutcome.NotRun, EcuTestOutcome.NotRun), (r.A, r.B));
        Assert.Equal("Not run", DA40EcuTestResult.Describe(r.A));
    }

    [Fact]
    public void AHealthyTestPassesOnceAtTheEndAndKeepsItsResult()
    {
        var r = new DA40EcuTestResult();
        int completions = 0;
        for (int i = 0; i < HealthyRun.Length; i++)
        {
            if (r.NoteStage(HealthyRun[i], i * 1000L)) completions++;
            if (HealthyRun[i] is > 0 and < 10) Assert.Equal(EcuTestOutcome.Running, r.A);
        }
        Assert.Equal(1, completions);
        // Let go afterwards, the stage drops back and the result stands.
        Assert.Equal((EcuTestOutcome.Pass, EcuTestOutcome.Pass), (r.A, r.B));
    }

    [Fact]
    public void ATestLetGoEarlyHasNoResult()
    {
        var r = new DA40EcuTestResult();
        foreach (double s in new[] { 0, 0.5, 1, 2, 0 }) Assert.False(r.NoteStage(s, 1000));
        Assert.Equal((EcuTestOutcome.NotRun, EcuTestOutcome.NotRun), (r.A, r.B));
        Assert.False(r.TakeFailure(0));
    }

    [Theory]
    // The stage and the fault ride one batch, in either order.
    [InlineData(true)]
    [InlineData(false)]
    public void AnEcuThatFaultsInTheTestFailsIt(bool faultFirst)
    {
        var r = new DA40EcuTestResult();
        r.NoteFault(1, false, 0);
        r.NoteStage(0, 0);
        r.NoteStage(0.5, 1000);
        r.NoteStage(1, 2000);
        if (faultFirst) { r.NoteFault(1, true, 3000); r.NoteStage(0, 3000); }
        else { r.NoteStage(0, 3000); r.NoteFault(1, true, 4000); }

        Assert.Equal((EcuTestOutcome.NotRun, EcuTestOutcome.Fail), (r.A, r.B));
        Assert.True(r.TakeFailure(1));
        Assert.False(r.TakeFailure(1));
        Assert.False(r.TakeFailure(0));
    }

    [Fact]
    public void AFaultLongAfterATestIsNotItsResult()
    {
        var r = new DA40EcuTestResult();
        r.NoteStage(0, 0);
        r.NoteStage(1, 1000);
        r.NoteStage(0, 2000);
        r.NoteFault(0, true, 2000 + DA40EcuTestResult.FaultGraceMs + 1);
        Assert.Equal(EcuTestOutcome.NotRun, r.A);

        // Nor after a completed one: the pass stands, and the ECU's own row says Fail.
        var done = new DA40EcuTestResult();
        for (int i = 0; i < HealthyRun.Length; i++) done.NoteStage(HealthyRun[i], i * 1000L);
        done.NoteFault(0, true, 13_000);
        Assert.Equal(EcuTestOutcome.Pass, done.A);
    }

    [Fact]
    public void AFailureTheHeldButtonRepeatsIsSaidOnceUntilTheNextPress()
    {
        var r = new DA40EcuTestResult();
        void FailOnce(long at)
        {
            r.NoteFault(0, false, at);
            r.NoteStage(1, at);
            r.NoteStage(0, at + 1000);
            r.NoteFault(0, true, at + 1000);
        }

        r.NoteStage(0, 0);
        FailOnce(1000);
        Assert.True(r.TakeFailure(0));
        FailOnce(6000);
        Assert.Equal(EcuTestOutcome.Fail, r.A);
        Assert.False(r.TakeFailure(0));

        r.NewPress();
        FailOnce(20_000);
        Assert.True(r.TakeFailure(0));
    }

    [Fact]
    public void AStageAlreadyAtCompleteWhenFirstReadIsNotNews()
        => Assert.False(new DA40EcuTestResult().NoteStage(10, 0));

    [Fact]
    public void ANewFlightForgetsTheResult()
    {
        var r = new DA40EcuTestResult();
        for (int i = 0; i < HealthyRun.Length; i++) r.NoteStage(HealthyRun[i], i * 1000L);
        r.Reset();
        Assert.Equal((EcuTestOutcome.NotRun, EcuTestOutcome.NotRun), (r.A, r.B));
    }

    [Theory]
    [InlineData(true, true, true, "ECU test complete, ECU A pass, ECU B pass")]
    [InlineData(true, false, false, "ECU test complete")]
    [InlineData(false, true, false, "ECU test, ECU A pass")]
    [InlineData(false, false, false, null)]
    public void TheEndIsOneSentenceLessWhatIsMuted(bool complete, bool a, bool b, string? expected)
        => Assert.Equal(expected, DA40EcuTestResult.CompletedText(complete, a, b));
}

/// <summary>The same, through the definition: what is spoken and what the rows show.</summary>
public class CowsDA40EcuTestSpeechTests
{
    private sealed class Capture : MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer
    {
        public Capture() : base(IntPtr.Zero) { }
        public List<string> All { get; } = new();
        public override void Announce(string m) { if (!Suppressed && !OwnerMute) All.Add(m); }
        public override void AnnounceImmediate(string m) { if (!OwnerMute) All.Add(m); }
        public override void AnnounceQueued(string m) { if (!Suppressed && !OwnerMute) All.Add(m); }
        public override void AnnounceWithQueue(string m) { if (!Suppressed && !OwnerMute) All.Add(m); }
    }

    private static string Row(CowsDA40Definition def, string key)
        => def.TryGetDisplayOverride(key, 1, out string text) ? text : "(none)";

    [Fact]
    public void AHealthyTestSaysNothingAtTheStartAndItsResultOnceAtTheEnd()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var speech = new Capture();
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 0, speech);
        Assert.Equal("Not run", Row(def, "DA40_ECU_TEST_FAIL_A"));

        // The model raises both flags with the first stage; the generic announcer must not get them.
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 0.5, speech);
        Assert.True(def.ProcessSimVarUpdate("DA40_ECU_TEST_FAIL_A", 1, speech));
        Assert.True(def.ProcessSimVarUpdate("DA40_ECU_TEST_FAIL_B", 1, speech));
        Assert.Equal("Test running", Row(def, "DA40_ECU_TEST_FAIL_A"));
        Assert.Empty(speech.All);

        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 6, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 10, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_FAIL_A", 0, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_FAIL_B", 0, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 0, speech);

        Assert.Equal(new[] { "ECU test complete, ECU A pass, ECU B pass" }, speech.All);
        Assert.Equal("Pass", Row(def, "DA40_ECU_TEST_FAIL_A"));
        Assert.Equal("Pass", Row(def, "DA40_ECU_TEST_FAIL_B"));
    }

    [Fact]
    public void AnEcuFailingTheTestIsSaidOnce()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var speech = new Capture();
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 0, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 1, speech);
        def.ProcessSimVarUpdate("DA40_ECU_TEST_STEP", 0, speech);
        def.ProcessSimVarUpdate("DA40_ECU_FAIL_B", 1, speech);

        Assert.Equal(new[] { "ECU B Test Result: Fail" }, speech.All);
        Assert.Equal("Fail", Row(def, "DA40_ECU_TEST_FAIL_B"));
        Assert.Equal("Not run", Row(def, "DA40_ECU_TEST_FAIL_A"));
    }
}
