using MSFSBlindAssist.FirstOfficer.C680;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// [FOC-6]: a start is put back only when the flow run that pressed the starter is the one stopped, and only
/// while the engine does not run. A finished run never cancels its token, so a later stop never reaches it.
/// </summary>
public class C680FoStartAbortTests
{
    [Fact]
    public void The_stopped_run_puts_back_a_start_whose_engine_does_not_run()
    {
        Assert.True(C680FoActionExecutor.ShouldAbortStart(startingRunStopped: true, engineRunning: 0));
        Assert.True(C680FoActionExecutor.ShouldAbortStart(startingRunStopped: true, engineRunning: double.NaN));
    }

    [Fact]
    public void A_running_engine_is_never_touched()
        => Assert.False(C680FoActionExecutor.ShouldAbortStart(startingRunStopped: true, engineRunning: 1));

    [Fact]
    public void A_finished_run_is_never_put_back_by_a_later_stop()
    {
        // The engine stopped after Parking, or lost in flight: the run that started it finished long ago.
        using var finishedRun = new CancellationTokenSource();
        Assert.False(C680FoActionExecutor.ShouldAbortStart(finishedRun.Token.IsCancellationRequested, engineRunning: 0));
    }

    [Theory]
    [InlineData(1, "C680_RUN_L")]
    [InlineData(2, "C680_RUN_R")]
    public void The_abort_is_the_lists_two_lines_in_order(int engine, string runStop)
        => Assert.Equal(new[] { ("C680_STARTER_DISENG", 1), (runStop, 0) }, C680FoActionExecutor.AbortStartWrites(engine));
}
