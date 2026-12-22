using MSFSBlindAssist.Forms.FBWA380;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28 D6: the OIS's plain toasts (key "ois-toast:") are queued, never interrupting; a question
/// ("ois-dialog:") and a result interrupt as before; every other tablet's alert interrupts as before.
/// </summary>
public class A350OisToastSpeechTests
{
    private static (string, string?, string) Alert(string? key, string text) => ("alert", key, text);

    [Fact]
    public void A_plain_ois_toast_is_queued()
    {
        var fresh = FbwEfbForm.TakeNewAlerts(new[] { Alert("ois-toast:Autosave completed", "Autosave completed") }, new HashSet<string>());
        Assert.Equal(new[] { ("Autosave completed", true) }, fresh);
        Assert.True(FbwEfbForm.AlertIsQueued("ois-toast:Autosave completed"));
    }

    [Fact]
    public void A_question_and_a_result_interrupt()
    {
        var fresh = FbwEfbForm.TakeNewAlerts(new[]
        {
            Alert("ois-dialog:Are you sure?", "Are you sure?"),
            Alert("ois-result:Results: RWY 04", "Results: RWY 04"),
        }, new HashSet<string>());
        Assert.Equal(new[] { ("Are you sure?", false), ("Results: RWY 04", false) }, fresh);
    }

    [Fact]
    public void A_warning_line_interrupts_and_is_said_once()
    {
        var said = new HashSet<string>();
        var alert = Alert("ois-warning:WARNING: FACTORED LD ABOVE RUNWAY LENGTH", "WARNING: FACTORED LD ABOVE RUNWAY LENGTH");
        Assert.Equal(new[] { ("WARNING: FACTORED LD ABOVE RUNWAY LENGTH", false) }, FbwEfbForm.TakeNewAlerts(new[] { alert }, said));
        Assert.Empty(FbwEfbForm.TakeNewAlerts(new[] { alert }, said));
    }

    [Fact]
    public void Another_tablets_alert_still_interrupts()
    {
        Assert.False(FbwEfbForm.AlertIsQueued(null));
        Assert.False(FbwEfbForm.AlertIsQueued(""));
        Assert.False(FbwEfbForm.AlertIsQueued("alert"));
        var fresh = FbwEfbForm.TakeNewAlerts(new[] { Alert(null, "Success: Saved"), Alert("alert", "Load fuel?") }, new HashSet<string>());
        Assert.Equal(new[] { ("Success: Saved", false), ("Load fuel?", false) }, fresh);
    }

    [Fact]
    public void A_toast_and_a_question_together_are_said_apart()
    {
        var fresh = FbwEfbForm.TakeNewAlerts(new[]
        {
            Alert("ois-toast:Autosave completed", "Autosave completed"),
            Alert("ois-dialog:Are you sure?", "Are you sure?"),
        }, new HashSet<string>());
        // Deferred 16: the form's own split, not a copy of it.
        Assert.Equal(("Are you sure?", "Autosave completed"), FbwEfbForm.SplitAlerts(fresh));
    }

    [Fact]
    public void The_split_joins_each_kind_and_leaves_an_empty_one_out()
    {
        Assert.Equal(((string?)null, (string?)null), FbwEfbForm.SplitAlerts(Array.Empty<(string, bool)>()));
        Assert.Equal(("Success: Saved. Load fuel?", (string?)null),
            FbwEfbForm.SplitAlerts(new[] { ("Success: Saved", false), ("Load fuel?", false) }));
        Assert.Equal(((string?)null, "Autosave completed"), FbwEfbForm.SplitAlerts(new[] { ("Autosave completed", true) }));
    }
}
