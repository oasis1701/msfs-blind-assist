using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The guard the owner asked for on 2026-11-21 ("Yes, add the guard") [A350-18]: the aircraft switches a side's MFD mouse off while
/// one of its text boxes has the focus, and every click is then dropped, the next typed entry landing in that box. Before each MFD
/// click MSFSBA reads the side's switch from a fresh reading and, only when it is off, presses the KCCU's ESC first, the
/// aircraft's own way to let a box go.
/// </summary>
public class A350MfdMouseTests
{
    /// <summary>An input whose sends, waits, clicks and switch reads are recorded in order; the reads answer in turn, then "on".</summary>
    private static (A350MfdInput Input, List<string> Log) Guarded(params bool?[] reads)
    {
        var log = new List<string>();
        var answers = new Queue<bool?>(reads);
        var input = new A350MfdInput(rpn => log.Add("send " + rpn), (ms, _) => { log.Add("wait " + ms); return Task.CompletedTask; },
            (side, x, y, _) => { log.Add($"click {side} {x} {y}"); return Task.FromResult(true); },
            (side, _) => { log.Add("read " + side); return Task.FromResult(answers.Count > 0 ? answers.Dequeue() : true); });
        return (input, log);
    }

    private static readonly string[] CursorToMfd = { "send 1 (>L:INI_MCDU1_MFD)", "wait 180", "send 0 (>L:INI_MCDU1_MFD)", "wait 50" };

    [Fact]
    public async Task With_the_mouse_on_the_click_goes_as_before()
    {
        var (input, log) = Guarded(true);
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, null));
        Assert.Equal(CursorToMfd.Concat(new[] { "read 0", "click 0 10 20", "wait 250" }), log);
    }

    [Fact]
    public async Task With_the_mouse_off_esc_is_pressed_first_and_the_click_follows()
    {
        var (input, log) = Guarded(false, true);
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, "350"));
        Assert.Equal(CursorToMfd.Concat(new[]
        {
            "read 0", "send 1 (>L:INI_MCDU1_ESC)", "wait 300", "read 0", "click 0 10 20", "wait 250",
            "send 1 (>L:INI_MCDU1_3)", "wait 150", "send 1 (>L:INI_MCDU1_5)", "wait 150", "send 1 (>L:INI_MCDU1_0)", "wait 150",
            "send 1 (>L:INI_MCDU1_ENTER)",
        }), log);
    }

    // Still off after ESC: the click would be dropped and the text would land in the box that kept the focus. Nothing more is sent.
    [Fact]
    public async Task With_the_mouse_still_off_after_esc_nothing_is_clicked_or_typed()
    {
        var (input, log) = Guarded(false, false);
        Assert.Equal(MfdAction.MouseOff, await input.ActAsync(0, 10, 20, "350"));
        Assert.Equal(CursorToMfd.Concat(new[] { "read 0", "send 1 (>L:INI_MCDU1_ESC)", "wait 300", "read 0" }), log);
        Assert.False(input.Busy);
    }

    // Plan v2-03 Task 5 (the controller's ruling, 2026-12-19): a switch that cannot be read holds the click, as one read off after ESC
    // does: a text typed after a dropped click would land in the box that kept the focus. No ESC goes out for it (it closes open lists).
    [Fact]
    public async Task A_switch_that_cannot_be_read_holds_the_click()
    {
        var (input, log) = Guarded((bool?)null);
        Assert.Equal(MfdAction.MouseOff, await input.ActAsync(0, 10, 20, "350"));
        Assert.Equal(CursorToMfd.Concat(new[] { "read 0" }), log);
        Assert.Equal(A350MfdInput.MouseUnreadSaid, input.LastRefusal);
    }

    // Read off, ESC pressed, and the second read cannot be made: held too.
    [Fact]
    public async Task A_switch_unread_after_esc_holds_the_click()
    {
        var (input, log) = Guarded(false, null);
        Assert.Equal(MfdAction.MouseOff, await input.ActAsync(0, 10, 20, null));
        Assert.DoesNotContain(log, l => l.StartsWith("click", StringComparison.Ordinal));
        Assert.Equal(A350MfdInput.MouseUnreadSaid, input.LastRefusal);
    }

    [Fact]
    public async Task The_first_officers_click_reads_the_first_officers_switch()
    {
        var (input, log) = Guarded(false, true);
        Assert.Equal(MfdAction.Done, await input.ActAsync(1, 10, 20, null));
        Assert.Contains("read 1", log);
        Assert.Contains("send 1 (>L:INI_MCDU2_ESC)", log);
    }

    // Clearing a field (the word CLR typed, ENTER) is a click like any other.
    [Fact]
    public async Task A_clear_is_guarded_too()
    {
        var (input, log) = Guarded(false, false);
        Assert.Equal(MfdAction.MouseOff, await input.ClearAsync(0, 300, 200));
        Assert.DoesNotContain(log, l => l.StartsWith("click", StringComparison.Ordinal));
    }

    // The display reader answers from one fresh reading each time it is asked: the switch is read as the click is made.
    [Fact]
    public async Task The_reader_reads_the_switch_from_a_fresh_reading()
    {
        // The flight of 2026-11-20: the captain's off, an ND text box in focus; let go before the third reading.
        var engine = new A350FakeEngine { MouseWith = (taken, side) => side == 1 || taken >= 3 };
        using var service = new A350DisplayService(engine);
        Assert.False(await service.MfdMouseOnAsync(0));
        Assert.True(await service.MfdMouseOnAsync(1));
        Assert.True(await service.MfdMouseOnAsync(0));
        Assert.Equal(3, engine.Taken);
    }

    // Unknown is never "off": a switch the component cannot tell, or none to ask.
    [Fact]
    public async Task A_switch_that_cannot_be_told_answers_unknown()
    {
        using var service = new A350DisplayService(new A350FakeEngine());
        Assert.Null(await service.MfdMouseOnAsync(0));
        using var broken = new A350DisplayService(new A350FakeEngine { MouseWith = (_, _) => throw new InvalidOperationException("broken") });
        Assert.Null(await broken.MfdMouseOnAsync(0));
        using var gone = new A350DisplayService(new A350FakeEngine { Attached = false, AttachWith = () => A350ReaderFailure.NotFound, MouseWith = (_, _) => true });
        Assert.Null(await gone.MfdMouseOnAsync(0));
    }

    // What the windows say when a press was not taken (the wording the owner may change).
    [Fact]
    public void The_refusal_names_the_way_out() =>
        Assert.Equal("The MFD did not take the press: a field is still in edit mode. Press Alt+X, then try again.", A350MfdInput.MouseOffSaid);
}
