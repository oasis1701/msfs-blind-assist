using System.Reflection;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Enter in the mailbox window presses a button only of the message the list shows (review of PR 392): it clicked the point of the last
/// list read, up to a second old, where a message arrived meanwhile draws its own answer buttons. Every click here goes to a fake: no
/// SEND reaches an aircraft.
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

    // Live at OMDB, 2026-12-25: the clearance answered, two status messages not closed.
    [Fact]
    public void With_the_arrows_alone_the_window_says_that_no_message_is_shown()
    {
        var uplink = Reading("v2_mailbox_uplink");
        var capture = uplink.Shown!.Capture;
        var kept = A350Mailbox.Read(capture).Where(l => l.Kind != "button").Select(l => l.Spoken).ToList();
        var keysAlone = capture.Texts.Where(t => t.Text.Trim() is "PRINT" or "RECALL" || t.Y > 270).ToList();
        var (lines, shown) = A350MailboxWindow.PageLines(uplink with { Shown = uplink.Shown with { Capture = capture with { Texts = keysAlone } } });
        Assert.NotEmpty(kept);
        Assert.Equal("No message shown.", shown[0]);
        Assert.Contains("Next message button", shown);
        Assert.Equal(-1, lines[0].ClickX);
    }

    [Fact]
    public async Task The_window_opens_on_its_first_line()
    {
        using var rig = new Rig(Reading("v2_mailbox_request"));
        await rig.Run("RefreshAsync", false);
        Assert.Equal(0, rig.Window.DisplayList.SelectedIndex);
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

    // Live at OMDB, 2026-12-25: two uplinks under one header, "0228Z FROM OMDB"; Next message was pressed and nothing was said.
    [Fact]
    public async Task The_message_an_arrow_brings_says_which_it_is()
    {
        var uplink = Reading("v2_mailbox_uplink");
        using var rig = new Rig(uplink);
        await rig.SelectAsync("Previous message button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(rig.Clicks.Count == 0 ? uplink : With(uplink, "6/6", "5/6"));
        await rig.Run("ActivateAsync");
        Assert.Single(rig.Clicks);
        Assert.Contains("Message 5 of 6", rig.Speech.All);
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

    /// <summary>The list on <paramref name="button"/> of <paramref name="before"/>, then the mailbox as <paramref name="after"/> has it: the
    /// line the selection is on now.</summary>
    private static async Task<string> FollowedAsync(string before, string button, string after)
    {
        using var rig = new Rig(Reading(before));
        await rig.SelectAsync(button);
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(Reading(after));
        await rig.Run("RefreshAsync", true);
        return rig.Window.DisplayList.SelectedItem!.ToString()!;
    }

    // Review of 2026-12-24: any button that vanished put the selection on SEND, another message's SEND too, one Enter from sending
    // what the pilot had not read. SEND is only where an answer picked to the message shown leads.
    [Theory]
    [InlineData("v2_sd_door_air", "PRINT button", "v2_mailbox_recall")]             // PRINT went with its message
    [InlineData("v2_mailbox_recall", "RECALL button", "v2_mailbox_request")]        // was SEND
    [InlineData("v2_sd_door_air", "RECALL button", "v2_mailbox_request")]           // was SEND
    [InlineData("v2_mailbox_wilco_sent", "CLOSE button", "v2_mailbox_wilco_ready")] // was SEND: CLOSE is no answer
    [InlineData("v2_mailbox_wilco_ready", "SEND button", "v2_mailbox_wilco_sending")]
    [InlineData("v2_mailbox_request", "SEND button", "v2_mailbox_recall")]
    [InlineData("v2_mailbox_request", "SEND button", "v2_sd_door_air")]             // nothing but PRINT and RECALL is drawn then
    [InlineData("v2_mailbox_wilco_ready", "SEND button", "v2_mailbox_request")]     // another message's SEND
    [InlineData("v2_sd_wheel_parked", "WILCO button", "v2_mailbox_wilco_ready")]    // answered, but another message shows
    [InlineData("v2_mailbox_request", "CANCEL button", "v2_mailbox_uplink")]        // another message's CANCEL
    [InlineData("v2_mailbox_wilco_sent", "CLOSE button", "v2_mailbox_uplink")]      // another message's CLOSE
    public async Task A_vanished_button_never_leaves_the_selection_on_one_that_acts(string before, string button, string after) =>
        Assert.DoesNotContain(" button", await FollowedAsync(before, button, after));

    // The same message with the answer picked: SEND is what it asks for now. A key still there under it keeps the selection.
    [Theory]
    [InlineData("WILCO button")]
    [InlineData("STANDBY button")]
    public async Task An_answer_picked_leads_to_send(string answer)
    {
        var ready = Reading("v2_mailbox_wilco_ready");
        using var rig = new Rig(With(With(ready, "WILCO", "OPEN"), "SEND", answer[..^7]));
        await rig.SelectAsync(answer);
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(ready);
        await rig.Run("RefreshAsync", true);
        Assert.Equal(A350MailboxWindow.SendButton, rig.Window.DisplayList.SelectedItem);
    }

    /// <summary>Another message of the same station in the same minute, of the same number: the clearance's squawk is another.</summary>
    private static A350ScreenReading SameHeader(A350ScreenReading reading) => With(reading, "SQUAWK 2441.", "SQUAWK 5342.");

    private static string Selected(Rig rig) => rig.Window.DisplayList.SelectedItem!.ToString()!;

    // Third round on this (review of 2026-12-24): under the same header SEND stayed selected and one Enter sent it for a message nobody read.
    [Theory]
    [InlineData("SEND button")]
    [InlineData("UNABLE button")]
    [InlineData("CANCEL button")]
    public async Task A_second_message_with_the_same_header_takes_the_selection_to_its_first_line(string button)
    {
        var ready = Reading("v2_mailbox_wilco_ready");
        using var rig = new Rig(ready);
        await rig.SelectAsync(button);
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(SameHeader(ready));
        await rig.Run("RefreshAsync", true);
        Assert.Equal("1043Z FROM OMDB", Selected(rig));
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
    }

    // The message changed while the pilot stood on PRINT, which is followed, or on a line of its text: the button that answers is then
    // one arrow away under a message they have not read. Enter says so and puts them on its first line; read, it is pressed.
    [Theory]
    [InlineData("PRINT button")]
    [InlineData("MSG 2/2")]
    [InlineData("1043Z FROM OMDB")]
    [InlineData("DEPARTURE. MNTN 4000.", true)]   // a line both messages hold, one lower in the second
    public async Task A_button_of_a_message_not_read_yet_is_refused_with_words(string stood, bool elsewhere = false)
    {
        var ready = Reading("v2_mailbox_wilco_ready");
        var other = SameHeader(ready);
        if (elsewhere) other = other with { Said = "On the center lower screen." };
        using var rig = new Rig(ready);
        await rig.SelectAsync(stood);
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(other);
        await rig.Run("RefreshAsync", true);
        Assert.Equal(stood, Selected(rig));

        void Arrow(string line) => rig.Window.DisplayList.SelectedIndex = rig.Window.DisplayList.Items.IndexOf(line);
        Arrow("UNABLE button");
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Equal(new[] { A350MailboxWindow.MessageChanged }, rig.Speech.Interrupts);
        Assert.Equal("1043Z FROM OMDB", Selected(rig));

        Arrow("SQUAWK 5342.");
        Arrow("UNABLE button");
        await rig.Run("ActivateAsync");
        Assert.Equal(new[] { PointOf(other, "UNABLE button") }, rig.Clicks);
    }

    // The list finds a row again by its words (DisplayList): a button of the same name lower in another message took the selection along
    // where Follow had left it on the text now at its place.
    [Fact]
    public async Task The_list_itself_never_carries_the_selection_to_another_messages_button()
    {
        using var rig = new Rig(Reading("v2_mailbox_request"));
        await rig.SelectAsync("CANCEL button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(With(Reading("v2_mailbox_uplink"), "1954Z FROM KUSA", "NO TIME DRAWN"));
        await rig.Run("RefreshAsync", true);
        Assert.Contains("CANCEL button", rig.Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()));
        Assert.DoesNotContain(" button", Selected(rig));
    }

    // The mailbox unread for a moment (a failed draw, a dark display) between two messages: the second is no more read for that.
    [Fact]
    public async Task A_message_that_comes_after_an_unread_mailbox_is_another_one_too()
    {
        var ready = Reading("v2_mailbox_wilco_ready");
        using var rig = new Rig(ready);
        await rig.SelectAsync("SEND button");
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(Nowhere);
        await rig.Run("RefreshAsync", true);
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(SameHeader(ready));
        await rig.Run("RefreshAsync", true);
        rig.Window.DisplayList.SelectedIndex = rig.Window.DisplayList.Items.IndexOf("SEND button");
        await rig.Run("ActivateAsync");
        Assert.Empty(rig.Clicks);
        Assert.Equal(new[] { A350MailboxWindow.MessageChanged }, rig.Speech.Interrupts);
    }

    [Fact]
    public async Task An_uplink_in_place_of_the_unsent_message_never_says_sent() =>
        Assert.Empty(await SendAsync(n => Reading(n < 2 ? "v2_mailbox_wilco_ready" : "v2_mailbox_uplink")));

    [Fact]
    public async Task A_key_still_there_keeps_the_selection() =>
        Assert.Equal("CANCEL button", await FollowedAsync("v2_mailbox_wilco_ready", "CANCEL button", "v2_mailbox_wilco_sending"));

    private static readonly A350ScreenReading Nowhere = new(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.NotShown);

    private static readonly A350ScreenReading Unread = new(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.Unreadable);

    /// <summary>SEND pressed on the WILCO made ready; <paramref name="after"/> gives each reading made since the click.</summary>
    private static async Task<IReadOnlyList<string>> SendAsync(Func<int, A350ScreenReading> after)
    {
        var ready = Reading("v2_mailbox_wilco_ready");
        using var rig = new Rig(ready);
        await rig.SelectAsync(A350MailboxWindow.SendButton);
        int since = 0;
        rig.Now = _ => Task.FromResult<A350ScreenReading?>(rig.Clicks.Count == 0 ? ready : after(since++));
        await rig.Run("ActivateAsync");
        Assert.Single(rig.Clicks);
        return rig.Speech.All;
    }

    [Fact]
    public async Task Sent_is_said_once_the_aircraft_shows_it() =>
        Assert.Equal(new[] { A350MailboxWindow.Sent }, await SendAsync(n => Reading(n < 2 ? "v2_mailbox_wilco_sending" : "v2_mailbox_wilco_sent")));

    // A system display that goes dark or off every screen after the press holds no message: it was taken for an emptied mailbox.
    [Fact]
    public async Task A_mailbox_that_cannot_be_seen_never_says_sent()
    {
        Assert.Empty(await SendAsync(_ => Nowhere));
        Assert.Empty(await SendAsync(_ => Reading("v2_mailbox_empty") with { Dark = true }));
        Assert.Equal(new[] { A350MailboxWindow.Sent }, await SendAsync(n => n < 3 ? Nowhere : Reading("v2_mailbox_empty")));
    }

    // With no reading of its own the list falls back to the monitor's latest, from before the press: SEND still stood there, the
    // look ended and "Sent" was never said.
    [Fact]
    public async Task A_failed_reading_after_send_is_looked_at_again()
    {
        Assert.Equal(new[] { A350MailboxWindow.Sent }, await SendAsync(n => n < 2 ? Unread : Reading("v2_mailbox_wilco_sent")));
        Assert.Empty(await SendAsync(_ => Reading("v2_mailbox_wilco_ready")));   // it stands there unsent: the list says so
    }

    // At a busy airport the aircraft draws SENDING a while after the press: the first readings still show SEND.
    [Fact]
    public async Task A_message_not_yet_sending_in_the_first_readings_is_looked_at_again() =>
        Assert.Equal(new[] { A350MailboxWindow.Sent }, await SendAsync(n => Reading(n < 3 ? "v2_mailbox_wilco_ready" : n < 5 ? "v2_mailbox_wilco_sending" : "v2_mailbox_wilco_sent")));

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
