using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// The ATC mailbox on 2.0.0: drawn by the center upper unit's second display (the
// system display, class SD, origin 841), in its own y 0 to 270. v2_mailbox_request holds a departure clearance request transferred
// from the MFD's ATC COM, not sent; v2_mailbox_empty the empty mailbox, v2_mailbox_cancelled the mailbox after CANCEL;
// v2_mailbox_uplink a departure clearance of two pages from ATC, recalled in cruise (the owner's flight of 2026-12-20);
// v2_mailbox_recall the mailbox emptied by his answer to a clearance, with the connection's two lines and RECALL (2026-12-21).
public class A350MailboxTests
{
    /// <summary>The system display's reading of a center upper unit capture, shown where the capture has it.</summary>
    internal static A350ScreenReading Reading(string fixture)
    {
        var split = A350UnitSplit.Split(A350Fixtures.Capture(fixture + ".json"));
        var (display, own) = split.Single(s => s.Display.Class == "SD");
        var shown = new A350ShownDisplay(A350Screen.SystemDisplay, A350Unit.CenterUpper, A350Half.Right, own, display.OriginX, display.OriginY, display.Scale);
        return new A350ScreenReading(A350Screen.SystemDisplay, shown, A350UnitState.On, A350UnitSplit.DrewNothing(own), null);
    }

    /// <summary>The engine and warning display's reading of the same capture.</summary>
    internal static A350ScreenReading EngineWarning(string fixture)
    {
        var split = A350UnitSplit.Split(A350Fixtures.Capture(fixture + ".json"));
        var (display, own) = split.Single(s => s.Display.Class == "EWD");
        var shown = new A350ShownDisplay(A350Screen.EngineWarning, A350Unit.CenterUpper, A350Half.Left, own, display.OriginX, display.OriginY, display.Scale);
        return new A350ScreenReading(A350Screen.EngineWarning, shown, A350UnitState.On, A350UnitSplit.DrewNothing(own), null);
    }

    private static A350DrawCapture Own(string fixture) => Reading(fixture).Shown!.Capture;

    private static List<string> Spoken(string fixture) => A350Mailbox.Read(Own(fixture)).Select(l => l.Spoken).ToList();

    // The measured band: the message's lines (own y 35 to 177) and its keys, nothing of the warning display below it (own y 307 on).
    [Fact]
    public void The_mailbox_reads_from_its_measured_band()
    {
        var spoken = Spoken("v2_mailbox_request");
        Assert.Equal(new[]
        {
            "0228Z TO EDHI, green",
            "REQUEST PREDEP, on cyan",
            "CLEARANCE DLH350 A359, on cyan",
            "TO LFBO AT EDHI STAND, on cyan",
            "A12 ATIS K, on cyan",
        }, spoken.Where(s => !s.EndsWith(" button", StringComparison.Ordinal)));
        Assert.Equal(new[] { "Previous page button", "Next page button", "PRINT button", "SEND button", "CANCEL button" },
            spoken.Where(s => s.EndsWith(" button", StringComparison.Ordinal)));
        Assert.Empty(Spoken("v2_mailbox_empty"));
        Assert.Empty(Spoken("v2_mailbox_cancelled"));
        // The warning display draws below the band on the same display: none of it is the mailbox's.
        Assert.Contains(Own("v2_mailbox_empty").Texts, t => t.Y > 270 && !string.IsNullOrWhiteSpace(t.Text));
    }

    // A WILCO sent at OMDB (2026-12-24): ready to send, SENDING, SENT 2 s later. "Sent" is said at SENT, not while it is sending;
    // a request of the pilot's own goes off the mailbox at once.
    [Fact]
    public void Sent_is_said_once_the_message_has_left()
    {
        var ready = A350Mailbox.Read(Own("v2_mailbox_wilco_ready"));
        Assert.Contains(ready, l => l.Spoken == A350MailboxWindow.SendButton);
        Assert.False(A350MailboxWindow.HasLeft(ready, ready));
        Assert.Null(A350MailboxWindow.HasLeft(ready, A350Mailbox.Read(Own("v2_mailbox_wilco_sending"))));
        Assert.True(A350MailboxWindow.HasLeft(ready, A350Mailbox.Read(Own("v2_mailbox_wilco_sent"))));
        Assert.True(A350MailboxWindow.HasLeft(A350Mailbox.Read(Own("v2_mailbox_request")), A350Mailbox.Read(Own("v2_mailbox_recall"))));
        Assert.True(A350MailboxWindow.HasLeft(ready, A350Mailbox.Read(Own("v2_mailbox_empty"))));
        Assert.Null(A350MailboxWindow.HasLeft(ready, null));   // a mailbox that cannot be read is no empty one
    }

    // An uplink took the unsent message's place, or the message was drawn with a SENT of its earlier answer: neither says it has left.
    [Fact]
    public void Another_message_or_an_old_sent_is_no_word_of_the_message_sent()
    {
        var ready = A350Mailbox.Read(Own("v2_mailbox_wilco_ready"));
        Assert.Null(A350MailboxWindow.HasLeft(ready, A350Mailbox.Read(Own("v2_mailbox_uplink"))));     // an OPEN message that draws SENT
        Assert.Null(A350MailboxWindow.HasLeft(ready, A350Mailbox.Read(Own("v2_sd_wheel_parked"))));
        var old = ready.Prepend(new MfdLine("text", "SENT, white", -1, -1)).ToList();
        Assert.False(A350MailboxWindow.HasLeft(old, old));
        Assert.True(A350MailboxWindow.HasLeft(old, A350Mailbox.Read(Own("v2_mailbox_wilco_sent")), sending: true));   // it read SENDING between
    }

    // The owner's mailbox at the stand at KJFK (2026-12-21, 17:18), after he answered his departure clearance: empty again, and
    // now with the aircraft's own RECALL key, which it draws once a message has been through the mailbox (v2_mailbox_empty, a
    // session with no message yet, draws none), and the two lines of the datalink connection the clearance came over. The window
    // lists them with no color word, and the key, the way back to the clearance; there is no page to turn.
    [Fact]
    public void An_emptied_mailbox_lists_the_aircrafts_RECALL_key()
    {
        Assert.Equal(new[] { "ACTIVE ATC: KUSA, green", "1 ADS-C CONNECTION, green", "RECALL button" }, Spoken("v2_mailbox_recall"));
        Assert.Equal(new[] { "ACTIVE ATC: KUSA", "1 ADS-C CONNECTION", "RECALL button" },
            A350MailboxWindow.PageLines(Reading("v2_mailbox_recall")).Shown);
        foreach (bool down in new[] { true, false })
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn(Reading("v2_mailbox_recall"), down));
    }

    // Review 3 (M8): a key the mailbox greys read as a working one.
    [Fact]
    public void A_button_says_its_colour_unless_it_is_white()
    {
        var capture = Own("v2_mailbox_request");
        var grey = capture with { Texts = capture.Texts.Select(t => t.Text.Trim() == "SEND" ? t with { Colour = new(0.5f, 0.5f, 0.5f, 1) } : t).ToList() };
        var spoken = A350Mailbox.Read(grey).Select(l => l.Spoken).ToList();
        Assert.Contains("SEND button, grey", spoken);
        Assert.Contains("PRINT button", spoken);
    }

    // The owner (2026-12-19, after the first 2.0.0 flight): no colour reading in the mailbox's messages ([A350-37]). The window lists
    // the request as drawn, its buttons after it; A350Mailbox.Read above keeps its colours for the reader's own logic.
    [Fact]
    public void The_window_lists_the_message_without_a_colour_word()
    {
        var expected = new[]
        {
            "0228Z TO EDHI",
            "REQUEST PREDEP",
            "CLEARANCE DLH350 A359",
            "TO LFBO AT EDHI STAND",
            "A12 ATIS K",
            "PRINT button", "SEND button", "CANCEL button",
        };
        Assert.Equal(expected, A350MailboxWindow.PageLines(Reading("v2_mailbox_request")).Shown);

        var was = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(expected, A350MailboxWindow.PageLines(Reading("v2_mailbox_request")).Shown);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = was; }
    }

    // The owner (2026-12-19): "there are previous and next page buttons here for multi-page messages, however this should behave
    // similarly to the MFD where there are no controls for this, but instead scrolling is only done with Page up / Page Down or
    // Alt+Up/Down Arrow. Please remove these buttons." The window lists no page arrow; its keys press the arrows where the reader
    // found them (the lower one is the next page), and every listed line still has its own click point.
    [Fact]
    public void The_window_lists_no_page_arrow_and_its_page_keys_press_them()
    {
        var reading = Reading("v2_mailbox_request");
        var (lines, shown) = A350MailboxWindow.PageLines(reading);
        Assert.DoesNotContain(shown, s => s.Contains("page", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lines, A350Mailbox.IsPageArrow);
        Assert.Equal(shown.Count, lines.Count);
        Assert.Equal(shown, lines.Select(A350Mailbox.Said));

        var read = A350Mailbox.Read(reading.Shown!.Capture);
        var next = read.Single(l => l.Spoken == "Next page button");
        var previous = read.Single(l => l.Spoken == "Previous page button");
        Assert.True(A350Mailbox.IsPageArrow(next) && A350Mailbox.IsPageArrow(previous));
        Assert.Equal((next.ClickX, next.ClickY), A350MailboxWindow.PageArrow(reading, down: true));
        Assert.Equal((previous.ClickX, previous.ClickY), A350MailboxWindow.PageArrow(reading, down: false));
        Assert.True(next.ClickY > previous.ClickY);

        // Shown away from its unit, the first line says where: the arrows are found all the same.
        var moved = reading with { Shown = reading.Shown with { Unit = A350Unit.CenterLower }, Said = "On the center lower screen." };
        Assert.Equal((next.ClickX, next.ClickY), A350MailboxWindow.PageArrow(moved, down: true));
        Assert.DoesNotContain(A350MailboxWindow.PageLines(moved).Lines, A350Mailbox.IsPageArrow);
    }

    // No arrow drawn (an empty mailbox), or no mailbox to read (dark, on no screen, not read yet, unreadable): nothing to press.
    [Fact]
    public void With_no_page_arrow_to_press_the_page_keys_have_no_click()
    {
        Assert.Null(A350MailboxWindow.PageArrow(Reading("v2_mailbox_empty"), down: true));
        Assert.Null(A350MailboxWindow.PageArrow(Reading("v2_mailbox_cancelled"), down: false));
        Assert.Null(A350MailboxWindow.PageArrow(Reading("v2_mailbox_request") with { Dark = true }, down: true));
        Assert.Null(A350MailboxWindow.PageArrow(null, down: true));
        Assert.Null(A350MailboxWindow.PageArrow(new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.NotShown), down: true));
        var request = Reading("v2_mailbox_request");
        Assert.Null(A350MailboxWindow.PageArrow(request with { Shown = request.Shown! with { Capture = request.Shown.Capture with { Error = "failed" } } }, down: true));
    }

    // The owner's flight of 2026-12-20: a departure clearance of two pages ("PGE 1/2"), Page Down to "PGE 2/2", and Page Down once
    // more showed "PGE 3/2" with no text. The aircraft draws both page arrows with every message, a request of one page too
    // (v2_mailbox_request), and takes a click on the lower one on the last page (debug.log of that flight: "Mailbox: click 591,116"
    // twice), so an arrow drawn is no page to turn to: the display's own page count is. The page keys turn only inside it.
    private static readonly MfdLine NextArrow = new("button", "Next page button", 590.5f, 115.5f),
        PreviousArrow = new("button", "Previous page button", 590.5f, 71.5f);

    /// <summary>A message's lines as the reader gives them: its header and body, its page count where it draws one, its arrows and a key.</summary>
    private static IReadOnlyList<MfdLine> Message(string? count)
    {
        var lines = new List<MfdLine> { new("text", "1954Z FROM KUSA, green", -1, -1), new("text", "CLRD TO KJFK, white", -1, -1) };
        if (count != null) lines.Add(new MfdLine("text", count, -1, -1));
        lines.AddRange(new[] { PreviousArrow, NextArrow, new MfdLine("button", "CLOSE button", 700, 30) });
        return lines;
    }

    private static void Refused(string said, ((float X, float Y)? Click, string? Refused) turn)
    {
        Assert.Null(turn.Click);
        Assert.Equal(said, turn.Refused);
    }

    [Theory]
    [InlineData("PGE 1/2, white", 1, 2)]
    [InlineData("PGE 2/2, white", 2, 2)]
    [InlineData("PGE 3/2, white", 3, 2)]
    [InlineData("PGE, white; 1/3, green", 1, 3)]
    [InlineData("PGE 10/12, white", 10, 12)]
    public void The_page_count_is_read_from_the_displays_own_line(string line, int page, int pages) =>
        Assert.Equal((page, pages), A350Mailbox.PageCount(Message(line)));

    [Fact]
    public void A_message_that_draws_no_page_count_has_none()
    {
        Assert.Null(A350Mailbox.PageCount(Message(null)));
        Assert.Null(A350Mailbox.PageCount(Message("MSG 1/2, white")));
        Assert.Null(A350Mailbox.PageCount(A350Mailbox.Read(Own("v2_mailbox_request"))));
        Assert.Null(A350Mailbox.PageCount(A350Mailbox.Read(Own("v2_mailbox_empty"))));
        // A button is never the count, whatever its name.
        Assert.Null(A350Mailbox.PageCount(new[] { new MfdLine("button", "PGE 1/2 button", 10, 10) }));
    }

    [Theory]
    [InlineData("PGE 1/2, white", true, true, null)]
    [InlineData("PGE 2/2, white", true, false, "Last page")]
    [InlineData("PGE 3/2, white", true, false, "Last page")]          // already past the end: no further
    [InlineData("PGE 2/2, white", false, true, null)]
    [InlineData("PGE 3/2, white", false, true, null)]                 // and the way back stays open
    [InlineData("PGE 1/2, white", false, false, "First page")]
    [InlineData("PGE 2/3, white", true, true, null)]
    [InlineData("PGE 2/3, white", false, true, null)]
    public void A_page_key_turns_only_inside_the_message(string count, bool down, bool clicks, string? said)
    {
        var (click, refused) = A350MailboxWindow.PageTurn(Message(count), down);
        Assert.Equal(said, refused);
        if (clicks) Assert.Equal(down ? (NextArrow.ClickX, NextArrow.ClickY) : (PreviousArrow.ClickX, PreviousArrow.ClickY), click);
        else Assert.Null(click);
    }

    // A message of one page draws its arrows and no count (v2_mailbox_request; the one-page uplinks of 2026-12-19 and 20 were
    // called out with none): there is no page to turn to, and nothing is pressed. So with no mailbox to read.
    [Fact]
    public void A_message_of_one_page_has_no_page_to_turn_to()
    {
        foreach (bool down in new[] { true, false })
        {
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn(Reading("v2_mailbox_request"), down));
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn(Message(null), down));
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn(Reading("v2_mailbox_empty"), down));
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn((A350ScreenReading?)null, down));
            Refused(A350MailboxWindow.NoPages, A350MailboxWindow.PageTurn(Reading("v2_mailbox_request") with { Dark = true }, down));
        }
    }

    // The owner's departure clearance, recalled in cruise on 2026-12-20 (v2_mailbox_uplink): the sixth of six messages, page 1 of
    // 2. The count is drawn under the page arrows, "PGE" at own (590, 195) over "1/2" at (590, 220).
    [Fact]
    public void The_recalled_clearance_reads_as_the_mailbox_shows_it()
    {
        Assert.Equal(new[]
        {
            "1954Z FROM KUSA, green",
            "CLRD TO KJFK. EEONS8, green",
            "DEPARTURE. CLB VIA SID., green",
            "EXPCT FL390 10 MIN AFT, green",
            "DP. DPRTR ON 126.1., green",
            "SQUAWK 5342. EXPCT RWY, green",
            "SENT, white",
            "MSG 6/6, white",
            "OPEN, cyan",
            "PGE 1/2, white",
            "Previous message button",
            "Next message button",
            "Previous page button",
            "Next page button",
            "PRINT button",
            "CLOSE button",
            "CANCEL button",
        }, Spoken("v2_mailbox_uplink"));
        // The window: no color word, and no page arrow (its page keys press them).
        Assert.Equal(new[]
        {
            "1954Z FROM KUSA", "CLRD TO KJFK. EEONS8", "DEPARTURE. CLB VIA SID.", "EXPCT FL390 10 MIN AFT", "DP. DPRTR ON 126.1.",
            "SQUAWK 5342. EXPCT RWY", "SENT", "MSG 6/6", "OPEN", "PGE 1/2",
            "Previous message button", "Next message button", "PRINT button", "CLOSE button", "CANCEL button",
        }, A350MailboxWindow.PageLines(Reading("v2_mailbox_uplink")).Shown);
    }

    // The page keys on that capture: page 1 of 2 turns forward and not back. The pages after it are the same draw with the count
    // the aircraft showed the owner after each Page Down ("2/2", then "3/2" over an empty page), written over the capture's.
    [Fact]
    public void The_page_keys_go_by_the_count_the_clearance_draws()
    {
        var uplink = Reading("v2_mailbox_uplink");
        A350ScreenReading Counting(string count)
        {
            var texts = uplink.Shown!.Capture.Texts.Select(t => t.Text == "1/2" ? t with { Text = count } : t).ToList();
            Assert.Contains(texts, t => t.Text == count);
            return uplink with { Shown = uplink.Shown with { Capture = uplink.Shown.Capture with { Texts = texts } } };
        }
        Assert.Equal((1, 2), A350Mailbox.PageCount(A350Mailbox.Read(Own("v2_mailbox_uplink"))));
        Assert.Contains("PGE 1/2", A350MailboxWindow.PageLines(uplink).Shown);
        Assert.Contains("MSG 6/6", A350MailboxWindow.PageLines(uplink).Shown);

        Assert.Equal((590.5f, 115.5f), A350MailboxWindow.PageTurn(uplink, down: true).Click);
        Refused("First page", A350MailboxWindow.PageTurn(uplink, down: false));
        Refused("Last page", A350MailboxWindow.PageTurn(Counting("2/2"), down: true));
        Assert.Equal((590.5f, 71.5f), A350MailboxWindow.PageTurn(Counting("2/2"), down: false).Click);
        Refused("Last page", A350MailboxWindow.PageTurn(Counting("3/2"), down: true));
        Assert.Equal((590.5f, 71.5f), A350MailboxWindow.PageTurn(Counting("3/2"), down: false).Click);
    }

    // The keys the other CDU and MFD windows scroll with: Page Up and Page Down, and Alt with Up or Down.
    [Fact]
    public void Page_up_page_down_and_alt_with_up_or_down_are_the_page_keys()
    {
        var keys = A350MailboxWindow.PageKeys;
        Assert.Equal(4, keys.Count);
        Assert.False(keys[Keys.PageUp]);
        Assert.True(keys[Keys.PageDown]);
        Assert.False(keys[Keys.Alt | Keys.Up]);
        Assert.True(keys[Keys.Alt | Keys.Down]);
        Assert.Equal("Next page", A350MailboxWindow.PageSaid(down: true));
        Assert.Equal("Previous page", A350MailboxWindow.PageSaid(down: false));
    }

    // The arrows between messages are another control, and no key of the window stands for them: drawn (here by a fill added at
    // each one's place; no 2.0.0 capture holds two messages yet), they stay buttons of the window.
    [Fact]
    public void The_arrows_between_messages_stay_buttons_of_the_window()
    {
        var home = Reading("v2_mailbox_request");
        var capture = home.Shown!.Capture;
        var arrows = capture.Elements.Where(e => ((int)e.X, (int)e.Y) is (28, 9) or (29, 125)).ToList();
        Assert.Equal(2, arrows.Count);
        var fills = arrows.Select(e => new DrawnShape("fill", e.X, e.Y, e.X + e.RectW, e.Y + e.RectH, 0));
        var drawn = capture with { Shapes = (capture.Shapes ?? Array.Empty<DrawnShape>()).Concat(fills).ToList() };
        var shown = A350MailboxWindow.PageLines(home with { Shown = home.Shown with { Capture = drawn } }).Shown;
        Assert.Contains("Previous message button", shown);
        Assert.Contains("Next message button", shown);
        Assert.DoesNotContain(shown, s => s.Contains("page", StringComparison.OrdinalIgnoreCase));
    }

    // A key the mailbox greys says so in the MFD window's word ("dimmed"), never as a colour; the line still has its click point.
    [Fact]
    public void The_window_says_a_grey_button_dimmed()
    {
        var home = Reading("v2_mailbox_request");
        var capture = home.Shown!.Capture;
        var grey = capture with { Texts = capture.Texts.Select(t => t.Text.Trim() == "SEND" ? t with { Colour = new(0.5f, 0.5f, 0.5f, 1) } : t).ToList() };
        var (lines, shown) = A350MailboxWindow.PageLines(home with { Shown = home.Shown with { Capture = grey } });
        Assert.Contains("SEND button, dimmed", shown);
        Assert.Contains("PRINT button", shown);
        Assert.DoesNotContain(shown, s => s.Contains("grey", StringComparison.Ordinal));
        Assert.True(lines[shown.ToList().IndexOf("SEND button, dimmed")].ClickX > 0);
    }

    // Each line of the mailbox as the pilot hears it, on the lines the reader gave for plan 22's live uplinks (A350UplinkReadOutTests'):
    // the header, the body, the counts and the status word as drawn, a line of two colours as one, a button by its name.
    [Theory]
    [InlineData("text", "2132Z FROM VCBI, green", "2132Z FROM VCBI")]
    [InlineData("text", "DEPART REQUEST STATUS ., white", "DEPART REQUEST STATUS .")]
    [InlineData("text", "MSG 3/3, white", "MSG 3/3")]
    [InlineData("text", "PGE 1/3, white", "PGE 1/3")]
    [InlineData("text", "OPEN, cyan", "OPEN")]
    [InlineData("text", "WILCO, on cyan", "WILCO")]
    [InlineData("text", "CLRD TO, white; OMDB, cyan", "CLRD TO OMDB")]
    [InlineData("text", "MAILBOX NOT AVAIL, ?", "MAILBOX NOT AVAIL")]
    [InlineData("button", "CLOSE button", "CLOSE button")]
    [InlineData("button", "UNABLE button, black", "UNABLE button")]
    [InlineData("button", "SEND button, grey", "SEND button, dimmed")]
    public void A_line_is_said_without_its_colours(string kind, string read, string said) =>
        Assert.Equal(said, A350Mailbox.Said(new MfdLine(kind, read, -1, -1)));

    /// <summary>The mailbox's lines from what each says: a status word in its color, the rest white.</summary>
    private static List<MfdLine> Lines(params string[] said) => said.Select(s => new MfdLine(s.EndsWith(" button", StringComparison.Ordinal) ? "button" : "text",
        s is "OPEN" or "WILCO" ? s + ", cyan" : s.EndsWith(" button", StringComparison.Ordinal) ? s : s + ", white", -1, -1)).ToList();

    // Flown 2026-12-23 (the Dubai DCL): WILCO pressed, the list kept its index and stood on UNABLE.
    [Fact]
    public void The_selection_never_lands_on_another_answer()
    {
        var asked = Lines("2052Z FROM OMDB", "CLEARED TO OEJN", "OPEN", "UNABLE button", "WILCO button", "PRINT button");
        var answered = Lines("2052Z FROM OMDB", "CLEARED TO OEJN", "WILCO", "PRINT button", "UNABLE button", "SEND button");
        var sent = Lines("2052Z FROM OMDB", "CLEARED TO OEJN", "SENT", "PRINT button", "CLOSE button");
        Assert.Equal(5, A350Mailbox.Follow(asked, 4, answered));      // WILCO -> SEND
        Assert.Equal(2, A350Mailbox.Follow(answered, 5, sent));       // SEND gone -> what became of it
        Assert.Equal(3, A350Mailbox.Follow(asked, 5, answered));      // a button still there is followed
        Assert.Equal(2, A350Mailbox.Follow(asked, 3, Lines("a", "b", "c", "CLOSE button")));
        Assert.Null(A350Mailbox.Follow(asked, 1, answered));          // reading the message: nothing moves
        Assert.Null(A350Mailbox.Follow(asked, 2, answered));          // OPEN became WILCO on the same line
        Assert.Null(A350Mailbox.Follow(asked, -1, answered));
        // Another message with the same answers: none of them is followed to it, nor SEND; its header is what the pilot stands on.
        var other = Lines("2101Z FROM OMDB", "CLIMB TO FL350", "OPEN", "UNABLE button", "WILCO button", "PRINT button", "SEND button");
        Assert.Equal(0, A350Mailbox.Follow(asked, 4, other));
        Assert.Equal(0, A350Mailbox.Follow(answered, 5, other));
        Assert.Null(A350Mailbox.Follow(asked, 5, other));             // PRINT, which sends nothing, is
    }

    // Two messages of one station within one minute draw the same header: only their number or their body tells them apart. The one
    // invariant [A350-60]: a button that acts stays selected only while the very message that was read stands.
    [Theory]
    [InlineData("MSG 1/2", "CLIMB TO FL350", "MSG 2/2", "CLIMB TO FL350", false)]     // the same words, another number
    [InlineData("MSG 1/2", "CLIMB TO FL350", "MSG 1/2", "DESCEND TO FL200", false)]   // the same number, another body
    [InlineData("MSG 1/2", "CLIMB TO FL350", "MSG 1/3", "CLIMB TO FL350", true)]      // one more waits
    [InlineData("PGE 1/2", "CLIMB TO FL350", "PGE 2/2", "THEN FL370", false)]         // a page not read yet
    public void A_button_that_acts_is_followed_only_under_the_very_message_that_was_read(string count, string body, string countNow, string bodyNow, bool stays)
    {
        foreach (string acting in new[] { "WILCO", "UNABLE", "STANDBY", "SEND", "CANCEL", "CLOSE", "ANY NEW KEY" })
        {
            var before = Lines("2052Z FROM OMDB", body, count, "OPEN", "PRINT button", acting + " button");
            var now = Lines("2052Z FROM OMDB", bodyNow, countNow, "OPEN", "PRINT button", acting + " button");
            Assert.Equal(stays, A350Mailbox.SameMessage(before, now));
            Assert.Equal(stays ? null : 0, A350Mailbox.Follow(before, 5, now));
            Assert.Equal(stays, A350Mailbox.ButtonNow(before, before[5], now) != null);
            Assert.Null(A350Mailbox.Follow(before, 4, now));          // PRINT acts on nothing: it is followed
        }
        // The message's own state is none of its words.
        var one = Lines("2052Z FROM OMDB", "CLIMB TO FL350", "WILCO", "CANCEL button");
        Assert.Null(A350Mailbox.Follow(one, 3, Lines("2052Z FROM OMDB", "CLIMB TO FL350", "SENDING", "CANCEL button")));
        Assert.True(A350Mailbox.SameMessage(one, Lines("2052Z FROM OMDB", "CLIMB TO FL350", "MSG 1/2", "SENT", "CANCEL button")));   // the first of what are now two
    }

    // A line that stands twice in a message: every reading put the selection back on the first, so the pilot could not read past the second.
    [Fact]
    public void The_selection_stays_on_the_second_of_two_equal_lines()
    {
        var twice = Lines("FROM OMDB", "AT PILOT DISCRETION", "THEN", "AT PILOT DISCRETION", "PRINT button");
        Assert.Null(A350Mailbox.Follow(twice, 3, twice));
        Assert.Null(A350Mailbox.Follow(twice, 1, twice));
        Assert.Equal(4, A350Mailbox.Follow(twice, 3, twice.Prepend(Lines("MSG 1/1")[0]).ToList()));
        Assert.Equal(1, A350Mailbox.Follow(twice, 3, twice.Take(3).ToList()));   // the second is gone: the one left
    }

    // The keys drawn at SEND's place with nothing of their own (the request draws CLOSE's and others there) are no buttons.
    [Fact]
    public void A_button_drawn_over_another_hides_it()
    {
        var spoken = Spoken("v2_mailbox_request");
        Assert.DoesNotContain("CLOSE button", spoken);
        Assert.Equal(3, spoken.Count(s => s.EndsWith(" button", StringComparison.Ordinal)) - spoken.Count(s => s.Contains("page button", StringComparison.Ordinal)));
    }

    [Fact]
    public void Its_arrows_are_named_where_they_are_drawn()
    {
        var spoken = Spoken("v2_mailbox_request");
        Assert.Contains("Previous page button", spoken);
        Assert.Contains("Next page button", spoken);
        Assert.DoesNotContain("Previous message button", spoken);   // one message: the arrows are not drawn
    }

    // The constants A350Mailbox took from 1.2.8 (minus 836), proven on 2.0.0 by v2_mailbox_uplink (the owner's clearance of
    // 2026-12-20, MSG 6/6, PGE 1/2): the message arrows at own (28, 9) and (29, 125), both drawn on the last message too, and the
    // body column 124 to 556 with MSG and its count left of it (x 77), PGE and its count right of it (x 590).
    [Fact]
    public void An_uplink_reads_its_counts_and_message_arrows_where_they_are_drawn()
    {
        var spoken = Spoken("v2_mailbox_uplink");
        Assert.Contains("Previous message button", spoken);
        Assert.Contains("Next message button", spoken);
        Assert.Contains(spoken, s => s.StartsWith("MSG ", StringComparison.Ordinal) && s.Contains('/'));
        Assert.Contains(spoken, s => s.StartsWith("PGE ", StringComparison.Ordinal) && s.Contains('/'));
        // The count's rows never join the message's: the header and the body come first, the counts after them.
        int header = spoken.FindIndex(s => s.Contains(" FROM ", StringComparison.Ordinal));
        Assert.True(header >= 0);
        Assert.True(spoken.FindIndex(s => s.StartsWith("MSG ", StringComparison.Ordinal)) > header);
    }

    // CANCEL is drawn last as 142 by 47 at own (638, 61), over the 143-wide key at 637: clicked at its middle. The measured click
    // through the unit's view at x + 841 emptied the mailbox: view (1549.5, 84.5).
    [Fact]
    public void A_button_is_clicked_at_its_middle_and_a_text_line_not_at_all()
    {
        var lines = A350Mailbox.Read(Own("v2_mailbox_request"));
        var cancel = lines.Single(l => l.Spoken == "CANCEL button");
        Assert.Equal(638 + 71f, cancel.ClickX);
        Assert.Equal(61 + 23.5f, cancel.ClickY);
        Assert.Equal(-1, lines.First().ClickX);
    }

    // While the aircraft powers up (OMDB, 2026-12-24 and again 2026-12-25).
    [Fact]
    public void With_no_power_for_it_the_mailbox_says_so_and_has_no_buttons()
    {
        var line = Assert.Single(A350Mailbox.Read(Own("v2_unit_center_upper_powerup1_002")));
        Assert.StartsWith("MAILBOX NOT AVAIL", line.Spoken, StringComparison.Ordinal);
        Assert.Equal(-1, line.ClickX);
    }

    // The center upper unit's two displays as the E/WD monitor and the SD window take them (A350Ewd.Pair, plan v2-05 Task 9; the 1.2.8
    // CTR gauge was composed here before): the mailbox reads the same there as from the system display's own capture (its window's,
    // A350Ewd.MailboxCapture's), and never as the warning display.
    [Fact]
    public void The_composed_ctr_reads_the_same_mailbox()
    {
        var pair = A350Ewd.Pair(new A350ScreenReading?[] { EngineWarning("v2_mailbox_request"), Reading("v2_mailbox_request") })!;
        Assert.Equal(A350Mailbox.Read(Own("v2_mailbox_request")), A350Mailbox.Read(pair));
        Assert.Equal(A350Mailbox.Read(Own("v2_mailbox_request")), A350Mailbox.Read(A350Ewd.MailboxCapture(pair)!));
        var warning = A350Ewd.Read(pair).Warning.Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(warning, s => s.Contains("REQUEST PREDEP", StringComparison.Ordinal) || s.Contains("PRINT", StringComparison.Ordinal) || s.Contains("VCBI", StringComparison.Ordinal));
        Assert.DoesNotContain(A350Ewd.Read(A350DarkTests.UnitOf("v2_ewd_apu_memos.json")).Warning, l => l.Spoken.Contains("MAILBOX", StringComparison.Ordinal));
        string text = A350EwdText.Build(pair);
        int mailbox = text.IndexOf("Mailbox:", StringComparison.Ordinal), warningAt = text.IndexOf("Warning display:", StringComparison.Ordinal);
        Assert.True(mailbox >= 0 && mailbox < warningAt, text);
        Assert.Contains("\nREQUEST PREDEP\n", text);
    }

    // On 2.0.0 the Alt+E window reads the unit's two screens, each in its own coordinates (plan v2-05 Task 3: A350Ewd.Pair, the
    // window's own path), not the composed gauge: the mailbox above the warning display there too, and none of it in the warning
    // display. Moved at integration from the 1.2.8 draw cut into halves onto v2_mailbox_request.
    [Fact]
    public void The_alt_e_window_reads_it_above_the_warning_display()
    {
        var pair = A350Ewd.Pair(new A350ScreenReading?[] { EngineWarning("v2_mailbox_request"), Reading("v2_mailbox_request") })!;
        var warningLines = A350Ewd.Read(pair).Warning.Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(warningLines, s => s.Contains("REQUEST PREDEP", StringComparison.Ordinal) || s.Contains("PRINT", StringComparison.Ordinal));
        string text = A350EwdText.Build(pair);
        int mailbox = text.IndexOf("Mailbox:", StringComparison.Ordinal), warning = text.IndexOf("Warning display:", StringComparison.Ordinal);
        Assert.True(mailbox >= 0 && mailbox < warning, text);
        // The mailbox's lines without a colour word ([A350-37]); the warning display under them keeps its colours.
        Assert.Equal(new[] { "0228Z TO EDHI", "REQUEST PREDEP", "CLEARANCE DLH350 A359", "TO LFBO AT EDHI STAND", "A12 ATIS K" },
            text[(mailbox + "Mailbox:".Length)..warning].Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    // The window reads the system display's reading: dark, shown nowhere or not read yet, it lists that and has nothing to press.
    [Fact]
    public void The_window_shows_a_dark_screen_and_nothing_to_press()
    {
        var dark = Reading("v2_mailbox_request") with { Dark = true };
        var (lines, shown) = A350MailboxWindow.PageLines(dark);
        Assert.Empty(lines);
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, shown);

        var nowhere = new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.NotShown);
        Assert.Equal(new[] { A350ScreenReading.NotShown }, A350MailboxWindow.PageLines(nowhere).Shown);
        Assert.Empty(A350MailboxWindow.PageLines(nowhere).Lines);

        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.NotAvailableYet }, A350MailboxWindow.PageLines(null).Shown);
        Assert.Equal(new[] { "The mailbox is empty." }, A350MailboxWindow.PageLines(Reading("v2_mailbox_empty")).Shown);
    }

    // A system display shown away from its unit says where, first, as the status display does; that line has nothing to press.
    [Fact]
    public void The_window_says_where_the_mailbox_is_in_its_first_line()
    {
        var home = Reading("v2_mailbox_request");
        var moved = home with { Shown = home.Shown! with { Unit = A350Unit.CenterLower }, Said = "On the center lower screen." };
        var (lines, shown) = A350MailboxWindow.PageLines(moved);
        Assert.Equal("On the center lower screen.", shown[0]);
        Assert.Equal(A350MailboxWindow.PageLines(home).Shown, shown.Skip(1));
        Assert.Equal(-1, lines[0].ClickX);
        Assert.Equal(shown.Count, lines.Count);
    }

    /// <summary>A mailbox input on fakes: the system display's readings in turn, the six views, every send and click recorded.</summary>
    private static (A350MailboxInput Input, List<string> Log) Rig(Func<IReadOnlyDictionary<A350Unit, A350UnitView>?> views, params A350ScreenReading?[] readings)
    {
        var log = new List<string>();
        var queue = new Queue<A350ScreenReading?>(readings);
        A350ScreenReading? last = null;
        var input = new A350MailboxInput(rpn => log.Add("send " + rpn), (_, _) => Task.CompletedTask,
            screen =>
            {
                log.Add("read " + screen);
                if (queue.Count > 0) last = queue.Dequeue();
                return Task.FromResult(last);
            },
            (view, x, y) =>
            {
                log.Add(FormattableString.Invariant($"click {view.Unit} {view.Guid} {x} {y}"));
                return Task.FromResult("ok");
            },
            _ => Task.FromResult(views()));
        return (input, log);
    }

    private static IReadOnlyDictionary<A350Unit, A350UnitView> Views() => new Dictionary<A350Unit, A350UnitView>
    {
        [A350Unit.InnerLeft] = new(A350Unit.InnerLeft, "VCockpit40 - WasmInstrument", 145, 1644, 1024),
        [A350Unit.InnerRight] = new(A350Unit.InnerRight, "VCockpit41 - WasmInstrument", 146, 1644, 1024),
        [A350Unit.CenterUpper] = new(A350Unit.CenterUpper, "VCockpit42 - WasmInstrument - crashReportA380", 147, 1644, 1024),
        [A350Unit.CenterLower] = new(A350Unit.CenterLower, "VCockpit43 - WasmInstrument", 149, 1638, 1024),
        [A350Unit.OuterLeft] = new(A350Unit.OuterLeft, "VCockpit44 - WasmInstrument", 150, 1644, 1024),
        [A350Unit.OuterRight] = new(A350Unit.OuterRight, "VCockpit45 - WasmInstrument", 151, 1644, 1024),
    };

    // The captain's KCCU MAILBOX key brings the cursor to it (held, then let go [A350-3]), then the click goes to the center upper
    // unit's view at the system display's own point plus its origin: CANCEL's middle as read (709, 84.5) at view (1550, 84.5), beside
    // the measured click (1549.5, 84.5) that emptied the mailbox. SEND is never pressed by a test.
    [Fact]
    public async Task The_mailbox_click_goes_to_its_unit()
    {
        var cancel = A350Mailbox.Read(Own("v2_mailbox_request")).Single(l => l.Spoken == "CANCEL button");
        var (input, log) = Rig(Views, Reading("v2_mailbox_request"));
        Assert.Equal(MfdAction.Done, await input.ActAsync(cancel.ClickX, cancel.ClickY));
        Assert.Equal(new[] { "send 1 (>L:INI_MCDU1_MAILBOX)", "send 0 (>L:INI_MCDU1_MAILBOX)" }, log.Where(l => l.StartsWith("send", StringComparison.Ordinal)));
        Assert.Equal(new[] { "click CenterUpper 147 1550 84.5" }, log.Where(l => l.StartsWith("click", StringComparison.Ordinal)));
        Assert.True(log.IndexOf("send 0 (>L:INI_MCDU1_MAILBOX)") < log.IndexOf("click CenterUpper 147 1550 84.5"));
    }

    [Fact]
    public async Task A_click_that_cannot_land_says_so()
    {
        var (input, log) = Rig(() => null, Reading("v2_mailbox_request"));
        Assert.Equal(MfdAction.Unreachable, await input.ActAsync(708.5f, 84.5f));
        Assert.DoesNotContain(log, l => l.StartsWith("click", StringComparison.Ordinal));
        Assert.Equal("The A350's screens could not be reached for a click.", input.LastRefusal);
        Assert.False(input.Busy);
    }

    [Fact]
    public async Task A_dark_mailbox_takes_no_click_and_says_so()
    {
        var (input, log) = Rig(Views, Reading("v2_mailbox_request") with { Dark = true });
        Assert.Equal(MfdAction.Dark, await input.ActAsync(708.5f, 84.5f));
        Assert.Equal(new[] { "read SystemDisplay" }, log);
        Assert.Equal("The mailbox is dark.", input.LastRefusal);

        var (nowhere, nowhereLog) = Rig(Views, new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.NotShown));
        Assert.Equal(MfdAction.NotShown, await nowhere.ActAsync(708.5f, 84.5f));
        Assert.Equal(new[] { "read SystemDisplay" }, nowhereLog);
        Assert.Equal("The mailbox is not shown on any screen.", nowhere.LastRefusal);
    }

    // A failed unit reads dark (the service maps Off and Failed to a dark reading): the press is refused in words, nothing sent.
    [Fact]
    public async Task A_failed_unit_takes_no_mailbox_press_and_says_so()
    {
        var (input, log) = Rig(Views, new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.Failed, true, null));
        Assert.Equal(MfdAction.Dark, await input.ActAsync(709, 84.5f));
        Assert.Equal(new[] { "read SystemDisplay" }, log);
        Assert.Equal("The mailbox is dark.", input.LastRefusal);
    }

    // A reading that could not be made, or whose capture failed, is no read of the mailbox: the window says it could not be read,
    // never that the mailbox is empty, and has nothing to press.
    [Fact]
    public void An_unread_mailbox_is_never_called_empty()
    {
        var request = Reading("v2_mailbox_request");
        var failedCapture = request with { Shown = request.Shown! with { Capture = request.Shown.Capture with { Error = "failed" } } };
        var unreadable = new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.Unreadable);
        foreach (var reading in new[] { failedCapture, unreadable })
        {
            var (lines, shown) = A350MailboxWindow.PageLines(reading);
            Assert.Empty(lines);
            Assert.Equal(new[] { A350ScreenReading.Unreadable }, shown);
        }
    }

    [Fact]
    public void A_clearance_offers_wilco_standby_and_unable_and_no_send()
    {
        var lines = Spoken("v2_mailbox_uplink_open");
        Assert.Equal("1043Z FROM OMDB, green", lines[0]);
        Assert.Contains("OPEN, cyan", lines);
        Assert.All(new[] { "WILCO button", "STANDBY button", "UNABLE button" }, key => Assert.Contains(key, lines));
        Assert.DoesNotContain("SEND button", lines);
    }

    // OMDB's departure clearance, WILCO picked: it stands on cyan until SEND, then on green while it goes.
    [Fact]
    public void A_picked_answer_shows_on_cyan_until_send()
    {
        var ready = Spoken("v2_mailbox_wilco_ready");
        Assert.Contains("WILCO, on cyan", ready);
        Assert.Contains("SEND button", ready);
        Assert.Contains("UNABLE button", ready);
        Assert.DoesNotContain("WILCO button", ready);
        var sending = Spoken("v2_mailbox_wilco_sending");
        Assert.Contains("WILCO, on green", sending);
        Assert.Contains("SENDING, white", sending);
        Assert.DoesNotContain("SEND button", sending);
    }
}
