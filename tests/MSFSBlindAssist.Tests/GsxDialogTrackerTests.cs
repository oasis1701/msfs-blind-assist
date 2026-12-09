using MSFSBlindAssist.Services.Gsx.Dialogs;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="GsxDialogTracker"/> turns one read per poll into the few moments worth acting on:
/// a dialog opened, was replaced, its progress text changed, it closed, or it cannot be read.
/// </summary>
public class GsxDialogTrackerTests
{
    private static GsxDialog D(int n, string text, int? percent = null) =>
        GsxDialog.Parse(percent is int p
            ? GsxDialogTests.ProgressJson(p.ToString(System.Globalization.CultureInfo.InvariantCulture), text, n)
            : "{\"present\":true,\"n\":" + n + ",\"caption\":\"Test\",\"text\":\"" + text
              + "\",\"buttons\":[{\"answer\":\"ok\",\"text\":\"OK\"}],\"plain\":\"" + text + "\"}");

    private static readonly GsxDialog Failed = GsxDialog.Parse("not json");
    private static readonly GsxDialog NoDialog = GsxDialog.Parse("{\"present\":false}");

    private static GsxDialog Unreadable(string plain = "Odd layout", string html = "<p>Odd layout</p>") =>
        GsxDialog.Parse("{\"present\":true,\"unreadable\":true,\"plain\":\"" + plain + "\",\"html\":\"" + html + "\"}");

    [Fact]
    public void A_dialog_opens_then_closes()
    {
        var t = new GsxDialogTracker();
        var a = D(1, "a");

        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, a));
        Assert.Same(a, t.Current);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, D(1, "a")));
        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
        Assert.Null(t.Current);
        Assert.Equal(GsxDialogChange.None, t.Observe(false, null));
    }

    [Fact]
    public void A_new_number_or_text_replaces()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));

        var second = D(2, "a");
        Assert.Equal(GsxDialogChange.Replaced, t.Observe(true, second));
        Assert.Same(second, t.Current);
        Assert.Equal(GsxDialogChange.Replaced, t.Observe(true, D(2, "other text")));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, D(2, "other text")));
    }

    [Fact]
    public void Progress_text_change_speaks_but_a_percent_tick_does_not()
    {
        var t = new GsxDialogTracker();

        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, D(1, "a", 10)));
        Assert.Equal(GsxDialogChange.ProgressTick, t.Observe(true, D(1, "a", 20)));
        Assert.Equal(20, t.Current!.ProgressPercent);
        Assert.Equal(GsxDialogChange.ProgressChanged, t.Observe(true, D(1, "b", 20)));
        Assert.Equal("b", t.Current!.Text);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, D(1, "b", 20)));
    }

    [Fact]
    public void A_blocking_dialog_after_a_progress_bar_replaces()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a", 10));

        Assert.Equal(GsxDialogChange.Replaced, t.Observe(true, D(1, "a")));
        Assert.Equal(GsxDialogChange.Replaced, t.Observe(true, D(1, "a", 10)));
    }

    [Fact]
    public void Unknown_page_state_keeps_the_open_dialog()
    {
        // The debugger not answering is "unknown", never "closed" (GDLG-7): the answer window
        // must not close and reopen because one poll was missed.
        var t = new GsxDialogTracker();
        var a = D(1, "a");
        t.Observe(true, a);

        Assert.Equal(GsxDialogChange.None, t.Observe(null, null));
        Assert.Equal(GsxDialogChange.None, t.Observe(null, Failed));
        Assert.Same(a, t.Current);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, D(1, "a")));
    }

    [Fact]
    public void Unreadable_fires_once_after_three_unreadable_reads()
    {
        var t = new GsxDialogTracker();

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Null(t.Current);
        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
        Assert.Equal(GsxDialogChange.None, t.Observe(false, null));
    }

    [Fact]
    public void Reads_that_fail_with_no_dialog_on_record_need_many_more_in_a_row()
    {
        // A sim that stutters as the dialog page appears fails a few reads in a row and then
        // shows a dialog that reads fine. Three such reads must not announce a dialog that
        // "cannot be read"; a page whose reads never work is still announced, later.
        var t = new GsxDialogTracker();

        for (int i = 1; i < GsxDialogTracker.FailedReadsBeforeUnreadable; i++)
            Assert.Equal(GsxDialogChange.None, t.Observe(true, i % 2 == 0 ? Failed : null));
        Assert.False(t.HasDialog);
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Failed));
        Assert.Equal("", t.UnreadablePlainText);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
    }

    [Fact]
    public void A_dialog_that_reads_after_a_few_failed_reads_just_opens()
    {
        var t = new GsxDialogTracker();

        for (int i = 0; i <= GsxDialogTracker.BadReadsBeforeUnreadable; i++)
            Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, D(1, "a")));
    }

    [Fact]
    public void A_failed_read_counts_toward_the_long_limit_only()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, Unreadable());
        t.Observe(true, Failed);

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable()));
    }

    [Fact]
    public void Unknown_page_state_does_not_count_as_a_bad_read()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, Unreadable());
        t.Observe(true, Unreadable());

        Assert.Equal(GsxDialogChange.None, t.Observe(null, null));
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable()));
    }

    [Fact]
    public void One_bad_read_between_good_ones_says_nothing()
    {
        var t = new GsxDialogTracker();
        var a = D(1, "a");
        t.Observe(true, a);

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Same(a, t.Current);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, D(1, "a")));
    }

    [Fact]
    public void A_failed_read_never_ends_an_open_dialog()
    {
        // A read that fails says nothing about what GSX shows: the dialog on record stays.
        var t = new GsxDialogTracker();
        var a = D(1, "a");
        t.Observe(true, a);

        for (int i = 0; i < 10; i++) Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Same(a, t.Current);
    }

    [Fact]
    public void Three_unreadable_reads_end_an_open_dialog()
    {
        // GSX positively shows something else now, in a layout the reader does not know: the
        // dialog on record is gone, and its answer window must not stay up for it.
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.NotNull(t.Current);
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable("Now this")));
        Assert.Null(t.Current);
        Assert.Equal("Now this", t.UnreadablePlainText);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable("Now this")));
        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
    }

    [Fact]
    public void A_good_read_resets_the_bad_count()
    {
        var t = new GsxDialogTracker();

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, D(1, "a")));
        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
    }

    [Fact]
    public void A_dialog_that_becomes_readable_after_all_opens()
    {
        var t = new GsxDialogTracker();
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) t.Observe(true, Unreadable());

        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, D(1, "a")));
        Assert.Equal("", t.UnreadablePlainText);
        // And it is one more appearance: the next unreadable run is reported again.
        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Unreadable()));
        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable()));
    }

    [Fact]
    public void HasDialog_covers_an_open_dialog_and_a_reported_unreadable_one()
    {
        var t = new GsxDialogTracker();
        Assert.False(t.HasDialog);

        t.Observe(true, D(1, "a"));
        Assert.True(t.HasDialog);
        t.Observe(false, null);
        Assert.False(t.HasDialog);

        // Bad reads that have not been reported yet are nothing the pilot knows about.
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable - 1; i++) t.Observe(true, Unreadable());
        Assert.False(t.HasDialog);
        t.Observe(true, Unreadable());
        Assert.True(t.HasDialog);

        t.Reset();
        Assert.False(t.HasDialog);
    }

    [Fact]
    public void UnreadableReported_holds_from_the_report_until_the_dialog_is_gone()
    {
        // What Access GSX's status line shows after the one announcement has passed.
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));
        Assert.False(t.UnreadableReported);

        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) t.Observe(true, Unreadable());
        Assert.True(t.UnreadableReported);
        t.Observe(true, Unreadable());
        Assert.True(t.UnreadableReported);

        t.Observe(false, null);
        Assert.False(t.UnreadableReported);
    }

    [Fact]
    public void A_listed_page_without_a_dialog_closes_only_after_several_reads()
    {
        // Measured 2026-12-09: between two dialogs GSX lists the next dialog's page 0.2 to 0.35 s
        // before that page has its dialog. Closing on the first such read would hide the answer
        // window and hand the keyboard to the simulator, only to take it back (GDLG-10).
        var t = new GsxDialogTracker();
        var a = D(1, "a");
        t.Observe(true, a);

        for (int i = 1; i < GsxDialogTracker.EmptyReadsBeforeClosed; i++)
        {
            Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
            Assert.Same(a, t.Current);
            Assert.True(t.HoldingEmptyPage);
        }
        Assert.Equal(GsxDialogChange.Closed, t.Observe(true, NoDialog));
        Assert.Null(t.Current);
        Assert.False(t.HoldingEmptyPage);
        Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
    }

    [Fact]
    public void The_next_dialog_after_an_empty_page_replaces_without_a_close()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));

        Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
        var second = D(2, "b");
        Assert.Equal(GsxDialogChange.Replaced, t.Observe(true, second));
        Assert.Same(second, t.Current);
        Assert.False(t.HoldingEmptyPage);

        // The count starts over with the new dialog.
        for (int i = 1; i < GsxDialogTracker.EmptyReadsBeforeClosed; i++)
            Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
        Assert.Equal(GsxDialogChange.Closed, t.Observe(true, NoDialog));
    }

    [Fact]
    public void A_page_no_longer_listed_closes_at_once_even_while_an_empty_page_is_held()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));
        t.Observe(true, NoDialog);

        Assert.Equal(GsxDialogChange.Closed, t.Observe(false, null));
        Assert.False(t.HoldingEmptyPage);
    }

    [Fact]
    public void A_failed_read_neither_counts_as_an_empty_page_nor_clears_the_count()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));
        for (int i = 1; i < GsxDialogTracker.EmptyReadsBeforeClosed; i++) t.Observe(true, NoDialog);

        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
        Assert.Equal(GsxDialogChange.None, t.Observe(null, null));
        Assert.NotNull(t.Current);
        Assert.Equal(GsxDialogChange.Closed, t.Observe(true, NoDialog));
    }

    [Fact]
    public void An_empty_page_with_nothing_on_record_is_nothing_to_hold()
    {
        var t = new GsxDialogTracker();

        Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
        Assert.False(t.HoldingEmptyPage);
        Assert.Equal(GsxDialogChange.Opened, t.Observe(true, D(1, "a")));
    }

    [Fact]
    public void A_reported_unreadable_dialog_is_held_over_an_empty_page_too()
    {
        var t = new GsxDialogTracker();
        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) t.Observe(true, Unreadable());

        for (int i = 1; i < GsxDialogTracker.EmptyReadsBeforeClosed; i++)
            Assert.Equal(GsxDialogChange.None, t.Observe(true, NoDialog));
        Assert.True(t.HasDialog);
        Assert.Equal(GsxDialogChange.Closed, t.Observe(true, NoDialog));
        Assert.False(t.HasDialog);
    }

    [Fact]
    public void Unreadable_carries_the_plain_text()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, Unreadable("first"));
        t.Observe(true, Unreadable("second"));

        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Unreadable("Pick a truck", "<b>Pick a truck</b>")));
        Assert.Equal("Pick a truck", t.UnreadablePlainText);
        Assert.Equal("<b>Pick a truck</b>", t.UnreadableHtml);

        t.Observe(false, null);
        Assert.Equal("", t.UnreadablePlainText);
        Assert.Equal("", t.UnreadableHtml);
    }

    [Fact]
    public void Failed_reads_alone_carry_no_text()
    {
        var t = new GsxDialogTracker();
        for (int i = 1; i < GsxDialogTracker.FailedReadsBeforeUnreadable; i++) t.Observe(true, Failed);

        Assert.Equal(GsxDialogChange.Unreadable, t.Observe(true, Failed));
        Assert.Equal("", t.UnreadablePlainText);
    }

    [Fact]
    public void Reset_forgets_silently()
    {
        var t = new GsxDialogTracker();
        t.Observe(true, D(1, "a"));

        t.Reset();

        Assert.Null(t.Current);
        Assert.Equal(GsxDialogChange.None, t.Observe(false, null));

        for (int i = 0; i < GsxDialogTracker.BadReadsBeforeUnreadable; i++) t.Observe(true, Unreadable());
        t.Reset();
        Assert.Equal(GsxDialogChange.None, t.Observe(false, null));

        // And the count of failed reads starts over.
        for (int i = 1; i < GsxDialogTracker.FailedReadsBeforeUnreadable; i++) t.Observe(true, Failed);
        t.Reset();
        Assert.Equal(GsxDialogChange.None, t.Observe(true, Failed));
    }
}
