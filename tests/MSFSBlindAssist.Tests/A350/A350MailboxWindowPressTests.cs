using System.Reflection;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Enter in the mailbox window presses a button only of the message the list shows (review of PR 392): it clicked the point of the last
/// list read, up to a second old, where a message arrived meanwhile draws its own answer buttons. SEND is never pressed by a test.
/// </summary>
public class A350MailboxWindowPressTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string NdHasIt = "The ND window is still using the KCCU: try again when it is done";

    private sealed class Rig : IDisposable
    {
        public readonly A350MailboxWindow Window;
        public readonly A350NdInput Nd;
        public readonly SpeechCapture Speech = new();
        public readonly List<(float X, float Y)> Clicks = new();
        public readonly List<string> Sent = new();

        /// <summary>A fresh reading of the system display, by the number of the reading.</summary>
        public Func<int, Task<A350ScreenReading?>> Now;
        private int _readings;

        public Rig(A350ScreenReading listed)
        {
            var turn = new A350KccuTurn();
            Now = _ => Task.FromResult<A350ScreenReading?>(listed);
            var input = new A350MailboxInput(Sent.Add, (_, _) => Task.CompletedTask, _ => Now(_readings++),
                (_, x, y) => { Clicks.Add((x, y)); return Task.FromResult("ok"); },
                _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(A350NdInputTests.SixViews()), turn);
            Nd = new A350NdInput(Sent.Add, null, turn);
            Window = new A350MailboxWindow(() => listed, () => Now(_readings++), input, Speech) { Wait = _ => Task.CompletedTask };
        }

        public Task Run(string method, params object[] args) => (Task)typeof(A350MailboxWindow).GetMethod(method, Hidden)!.Invoke(Window, args)!;

        public async Task SelectAsync(string button)
        {
            await Run("RefreshAsync", false);
            int row = Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()!).ToList().IndexOf(button);
            Assert.True(row >= 0, button + " is listed");
            Window.DisplayList.SelectedIndex = row;
            _readings = 0;
        }

        public void Dispose() => Window.Dispose();
    }

    private static A350ScreenReading Reading(string fixture) => A350MailboxTests.Reading(fixture);

    /// <summary>A reading with one of its texts drawn as another.</summary>
    private static A350ScreenReading With(A350ScreenReading reading, string text, string instead)
    {
        var capture = reading.Shown!.Capture;
        Assert.Contains(capture.Texts, t => t.Text.Trim() == text);
        var texts = capture.Texts.Select(t => t.Text.Trim() == text ? t with { Text = instead } : t).ToList();
        return reading with { Shown = reading.Shown with { Capture = capture with { Texts = texts } } };
    }

    /// <summary>Where a button of the mailbox lies in the view of the unit that shows it.</summary>
    private static (float, float) PointOf(A350ScreenReading reading, string button)
    {
        var line = A350Mailbox.Read(reading.Shown!.Capture).Single(l => A350Mailbox.Said(l) == button);
        return A350UnitClick.ToView(reading.Shown, A350NdInputTests.SixViews()[reading.Shown.Unit], line.ClickX, line.ClickY);
    }

    [Fact]
    public async Task A_button_of_the_message_listed_is_pressed()
    {
        var request = Reading("v2_mailbox_request");
        using var rig = new Rig(request);
        await rig.SelectAsync("CANCEL button");
        await rig.Run("ActivateAsync");
        Assert.Equal(new[] { PointOf(request, "CANCEL button") }, rig.Clicks);
        Assert.Empty(rig.Speech.Interrupts);
    }

    [Fact]
    public async Task Another_message_on_the_display_takes_no_press_and_is_said()
    {
        using var rig = new Rig(Reading("v2_mailbox_request"));
        await rig.SelectAsync("CANCEL button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(Reading("v2_mailbox_uplink"));
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Empty(rig.Sent);
        Assert.Equal(new[] { "The message changed: nothing was pressed" }, rig.Speech.Interrupts);
        Assert.Contains("MSG 6/6", rig.Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()));   // the list shows the new one at once
    }

    // The message arrives while the cursor key is held: the reading the click goes by has it, and nothing is clicked.
    [Fact]
    public async Task A_message_that_arrives_after_the_cursor_key_takes_no_press_either()
    {
        var request = Reading("v2_mailbox_request");
        using var rig = new Rig(request);
        await rig.SelectAsync("CANCEL button");
        rig.Now = n => Task.FromResult<A350ScreenReading?>(n == 0 ? request : Reading("v2_mailbox_uplink"));
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Equal(A350MailboxWindow.MessageChanged, rig.Speech.Interrupts.Single());
    }

    // Two messages draw the same answer buttons at the same places: the words of the message decide, not the button's alone.
    [Fact]
    public async Task The_same_button_under_another_message_is_not_pressed()
    {
        var request = Reading("v2_mailbox_request");
        using var rig = new Rig(request);
        await rig.SelectAsync("PRINT button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(With(request, "A12 ATIS K", "B7 ATIS L"));
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Equal(A350MailboxWindow.MessageChanged, rig.Speech.Interrupts.Single());
    }

    // One more message waiting, or the status beside it, does not make the message shown another one.
    [Theory]
    [InlineData("6/6", "6/7")]
    [InlineData("OPEN", "WILCO")]
    public async Task The_same_message_with_another_count_or_status_is_pressed(string text, string instead)
    {
        var uplink = Reading("v2_mailbox_uplink");
        using var rig = new Rig(uplink);
        await rig.SelectAsync("PRINT button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(With(uplink, text, instead));
        await rig.Run("ActivateAsync");
        Assert.Equal(new[] { PointOf(uplink, "PRINT button") }, rig.Clicks);
    }

    [Fact]
    public void A_messages_own_words_are_its_header_and_its_body()
    {
        var lines = new[]
        {
            new MfdLine("text", "2132Z FROM VCBI, green", -1, -1), new MfdLine("text", "CLEARED, white", -1, -1), new MfdLine("text", "MSG 2/3, white", -1, -1),
            new MfdLine("text", "OPEN, cyan", -1, -1), new MfdLine("text", "PGE 1/2, white", -1, -1), new MfdLine("button", "WILCO button", 10, 20),
        };
        Assert.Equal(new[] { "2132Z FROM VCBI", "CLEARED" }, A350Mailbox.MessageWords(lines));
    }

    [Fact]
    public async Task With_no_fresh_reading_nothing_is_pressed_and_it_is_said()
    {
        using var rig = new Rig(Reading("v2_mailbox_request"));
        await rig.SelectAsync("CANCEL button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(null);
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Empty(rig.Sent);
        Assert.Equal(new[] { A350ScreenReading.Unreadable }, rig.Speech.Interrupts);
    }

    [Fact]
    public async Task A_second_enter_while_the_first_still_reads_presses_nothing_more()
    {
        var request = Reading("v2_mailbox_request");
        using var rig = new Rig(request);
        await rig.SelectAsync("CANCEL button");
        var reading = new TaskCompletionSource<A350ScreenReading?>();
        rig.Now = _ => reading.Task;
        var first = rig.Run("ActivateAsync");
        var second = rig.Run("ActivateAsync");
        reading.SetResult(request);
        await Task.WhenAll(first, second);
        Assert.Single(rig.Clicks);
    }

    [Fact]
    public async Task While_another_window_has_the_kccu_a_press_says_whose_it_is()
    {
        using var rig = new Rig(Reading("v2_mailbox_uplink"));
        await rig.SelectAsync("PRINT button");
        using (rig.Nd.Hold())
        {
            await rig.Run("ActivateAsync");
            await rig.Run("PageAsync", true);
        }
        Assert.Empty(rig.Clicks);
        Assert.Empty(rig.Sent);
        Assert.Equal(new[] { NdHasIt, NdHasIt }, rig.Speech.Interrupts);
        Assert.DoesNotContain("Next page", rig.Speech.All);
    }
}
