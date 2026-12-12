using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="GsxDialogAnswerLock"/>: which button press the answer window takes, what it does
/// with an answer's result, and when its buttons take a press again. The window itself needs a
/// dialog in the simulator; these rules do not.
/// </summary>
public class GsxDialogAnswerLockTests
{
    [Fact]
    public void A_second_press_is_not_taken_while_an_answer_is_on_its_way()
    {
        var answerLock = new GsxDialogAnswerLock();

        Assert.True(answerLock.TryBegin(out _));
        Assert.True(answerLock.Locked);
        Assert.False(answerLock.TryBegin(out _));
    }

    [Theory]
    [InlineData(GsxDialogAnswerResult.Gone, GsxDialogAnswerFollowUp.SayGone)]
    [InlineData(GsxDialogAnswerResult.Changed, GsxDialogAnswerFollowUp.SayGone)]
    [InlineData(GsxDialogAnswerResult.Failed, GsxDialogAnswerFollowUp.SayFailed)]
    public void An_answer_that_did_not_go_through_is_said_and_frees_the_buttons(
        GsxDialogAnswerResult result, GsxDialogAnswerFollowUp expected)
    {
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int ticket);

        Assert.Equal(expected, answerLock.Complete(ticket, result));
        Assert.False(answerLock.Locked);
        Assert.True(answerLock.TryBegin(out _));
    }

    [Theory]
    [InlineData(GsxDialogAnswerResult.Ok)]
    [InlineData(GsxDialogAnswerResult.Unknown)]
    public void An_answer_that_may_have_gone_through_keeps_the_buttons_locked_and_says_nothing(GsxDialogAnswerResult result)
    {
        // Whether GSX acted is the watcher's to say, on a read of the page (GDLG-11).
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int ticket);

        Assert.Equal(GsxDialogAnswerFollowUp.AwaitVerdict, answerLock.Complete(ticket, result));
        Assert.True(answerLock.Locked);
        Assert.False(answerLock.TryBegin(out _));
    }

    [Fact]
    public void The_watchers_verdict_frees_the_buttons()
    {
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int ticket);
        answerLock.Complete(ticket, GsxDialogAnswerResult.Ok);

        answerLock.VerdictArrived();

        Assert.False(answerLock.Locked);
    }

    [Fact]
    public void A_verdict_does_not_free_an_answer_that_is_still_on_its_way()
    {
        // It is about an earlier answer; the press now in flight must not be doubled.
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out _);

        answerLock.VerdictArrived();

        Assert.True(answerLock.Locked);
    }

    [Fact]
    public void With_no_verdict_the_buttons_are_freed_by_the_answers_own_ticket()
    {
        // Reads that keep failing give no verdict: the window must not stay locked for good.
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int ticket);
        answerLock.Complete(ticket, GsxDialogAnswerResult.Ok);

        answerLock.Release(ticket);

        Assert.False(answerLock.Locked);
    }

    [Fact]
    public void An_earlier_answers_late_release_does_not_free_a_later_answer()
    {
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int first);
        answerLock.Complete(first, GsxDialogAnswerResult.Ok);
        answerLock.VerdictArrived();
        answerLock.TryBegin(out int second);

        answerLock.Release(first);

        Assert.True(answerLock.Locked);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void A_result_for_a_dialog_that_changed_meanwhile_is_dropped()
    {
        // Closed or replaced while the answer was on its way: the window follows the watcher.
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int ticket);

        answerLock.DialogChanged();

        Assert.False(answerLock.Locked);
        Assert.Equal(GsxDialogAnswerFollowUp.Nothing, answerLock.Complete(ticket, GsxDialogAnswerResult.Failed));
        Assert.True(answerLock.TryBegin(out _));
    }

    [Fact]
    public void A_stale_result_does_not_touch_the_next_dialogs_answer()
    {
        var answerLock = new GsxDialogAnswerLock();
        answerLock.TryBegin(out int first);
        answerLock.DialogChanged();
        answerLock.TryBegin(out int second);

        Assert.Equal(GsxDialogAnswerFollowUp.Nothing, answerLock.Complete(first, GsxDialogAnswerResult.Failed));
        answerLock.Release(first);

        Assert.True(answerLock.Locked);
        Assert.Equal(GsxDialogAnswerFollowUp.SayFailed, answerLock.Complete(second, GsxDialogAnswerResult.Failed));
    }

    [Fact]
    public void The_fallback_unlock_comes_clearly_after_the_watchers_verdict()
    {
        // The verdict needs AnswerNotTakenMs, then a poll and its read.
        Assert.True(GsxDialogAnswerLock.UnlockWithoutVerdictMs
            >= GsxDialogWatcher.AnswerNotTakenMs + GsxDialogWatcher.PollMs + 2 * 1500);
    }
}
