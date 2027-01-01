using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28 (D14): the uplink itself is read out once when it arrives, from the mailbox's draw (A350UplinkCallout): its header
/// ("2132Z FROM VCBI") and its body, as drawn and without colors, said once two reads agree, behind its own Ctrl+M row. A request
/// the pilot transferred (no FROM header) is never said, nor the same uplink on another page. (Moved here from plan 22's
/// A350UplinkCalloutTests, deferred 30.)
/// </summary>
public class A350UplinkReadOutTests
{
    // A message of several pages ends with the display's own page count (final review I3); a one-page message says none.
    private const string Status =
        "ATC message: 2132Z FROM VCBI. DEPART REQUEST STATUS . FSM 2124 261102 VCBI UAE111 RCD REQUEST BEING PROCESSED STANDBY IF NO RESPONSE IN 2, PGE 1/3";

    private const string Clearance = "ATC message: 2133Z FROM VCBI. CLRD TO OMDB. BASU2D DEPARTURE. MNTN 2500. SQUAWK 1441.";

    // The call-out takes the mailbox's lines (A350Mailbox.Read's), not a draw: no 2.0.0 capture holds an uplink yet (A350MailboxTests'
    // skipped "needs a 2.0.0 capture: an ATC uplink in the mailbox"), so the uplinks are written out here as lines, in the words and
    // order the reader gave for plan 22's live uplinks at VCBI (2026-11-02): the status message (three pages) and the clearance.

    private static MfdLine Text(string spoken) => new("text", spoken, -1, -1);

    private static MfdLine Button(string name) => new("button", name + " button", 100, 100);

    private static readonly IReadOnlyList<MfdLine> StatusUplink = new[]
    {
        Text("2132Z FROM VCBI, green"), Text("DEPART REQUEST STATUS ., white"), Text("FSM 2124 261102 VCBI, white"),
        Text("UAE111 RCD REQUEST, white"), Text("BEING PROCESSED STANDBY, white"), Text("IF NO RESPONSE IN 2, white"),
        Text("MSG 3/3, white"), Text("OPEN, cyan"), Text("PGE 1/3, white"),
        Button("Previous message"), Button("Next message"), Button("Previous page"), Button("Next page"), Button("PRINT"), Button("CLOSE"),
    };

    private static readonly IReadOnlyList<MfdLine> ClearanceUplink = new[]
    {
        Text("2133Z FROM VCBI, green"), Text("CLRD TO OMDB. BASU2D, white"), Text("DEPARTURE. MNTN 2500., white"), Text("SQUAWK 1441., white"),
        Text("MSG 3/3, white"), Text("OPEN, cyan"),
        Button("Previous message"), Button("Next message"), Button("Previous page"), Button("Next page"), Button("PRINT"), Button("RECALL"),
        Button("WILCO"), Button("STANDBY"), Button("UNABLE"),
    };

    /// <summary>The clearance with WILCO picked, not sent: WILCO on cyan where OPEN was, SEND and CANCEL in place of WILCO and STANDBY.</summary>
    private static readonly IReadOnlyList<MfdLine> ClearanceWilcoStaged = new[]
    {
        Text("2133Z FROM VCBI, green"), Text("CLRD TO OMDB. BASU2D, white"), Text("DEPARTURE. MNTN 2500., white"), Text("SQUAWK 1441., white"),
        Text("MSG 3/3, white"), Text("WILCO, on cyan"),
        Button("Previous message"), Button("Next message"), Button("Previous page"), Button("Next page"), Button("PRINT"), Button("RECALL"),
        Button("SEND"), Button("CANCEL"), Button("UNABLE"),
    };

    private static IReadOnlyList<MfdLine> Mailbox(string uplink) => uplink switch
    {
        "status" => StatusUplink,
        "clearance" => ClearanceUplink,
        "wilco staged" => ClearanceWilcoStaged,
        _ => throw new ArgumentException(uplink),
    };

    private static readonly IReadOnlyList<MfdLine> Empty = Array.Empty<MfdLine>();

    /// <summary>Each mailbox read in turn, powered and not settling; what was said.</summary>
    private static List<string> Feed(A350UplinkCallout callout, params IReadOnlyList<MfdLine>[] reads) =>
        reads.Select(r => callout.Observe(r, powered: true, settling: false)).OfType<string>().ToList();

    /// <summary>The status uplink on its second page: its header stays, its body and its page count change.</summary>
    private static IReadOnlyList<MfdLine> StatusPageTwo()
    {
        var first = new[] { "DEPART REQUEST STATUS ., white", "FSM 2124 261102 VCBI, white", "UAE111 RCD REQUEST, white",
            "BEING PROCESSED STANDBY, white", "IF NO RESPONSE IN 2, white" };
        var page = new List<MfdLine>();
        foreach (var line in Mailbox("status"))
        {
            if (line.Spoken == first[0])
            {
                page.Add(line with { Spoken = "MINS REQUEST NEW, white" });
                page.Add(line with { Spoken = "FLIGHT IN APP, white" });
            }
            else if (!first.Contains(line.Spoken))
                page.Add(line.Spoken == "PGE 1/3, white" ? line with { Spoken = "PGE 2/3, white" } : line);
        }
        return page;
    }

    [Fact]
    public void An_uplink_is_said_once_with_its_header_and_page()
    {
        var status = Mailbox("status");
        Assert.Equal(new[] { Status }, Feed(new A350UplinkCallout(), Empty, Empty, status, status, status, status));
    }

    [Fact]
    public void One_read_alone_says_nothing()
    {
        Assert.Empty(Feed(new A350UplinkCallout(), Empty, Empty, Mailbox("status"), Empty, Empty));
    }

    [Fact]
    public void The_mailbox_at_the_first_read_is_the_baseline()
    {
        var status = Mailbox("status");
        Assert.Empty(Feed(new A350UplinkCallout(), status, status, status));
    }

    // Deferred 28: the very first read is no agreement of its own, an empty mailbox included: two reads that agree are needed.
    [Fact]
    public void The_very_first_read_needs_a_second_to_agree()
    {
        var status = Mailbox("status");
        Assert.Empty(Feed(new A350UplinkCallout(), Empty, status, status));
    }

    [Fact]
    public void Every_read_while_settling_is_the_baseline()
    {
        var callout = new A350UplinkCallout();
        var status = Mailbox("status");
        Feed(callout, Empty, Empty);
        Assert.Null(callout.Observe(status, powered: true, settling: true));
        Assert.Null(callout.Observe(status, powered: true, settling: true));
        Assert.Empty(Feed(callout, status, status));
    }

    // Deferred 27: the first read of a settle (a flight loaded) forgets the uplinks heard, so a flight restarted at the same sim
    // time says its uplink again when it comes.
    [Fact]
    public void A_flight_load_forgets_the_uplinks_heard()
    {
        var callout = new A350UplinkCallout();
        var status = Mailbox("status");
        Assert.Equal(new[] { Status }, Feed(callout, Empty, Empty, status, status));
        Assert.Null(callout.Observe(Empty, powered: true, settling: true));
        Assert.Null(callout.Observe(Empty, powered: true, settling: true));
        Assert.Equal(new[] { Status }, Feed(callout, Empty, Empty, status, status));

        // Without a load, the same uplink back is no news.
        var heard = new A350UplinkCallout();
        Feed(heard, Empty, Empty, status, status);
        Assert.Empty(Feed(heard, Empty, Empty, status, status));
    }

    [Fact]
    public void A_draft_the_pilot_transferred_is_not_said()
    {
        var draft = A350Mailbox.Read(A350MailboxTests.Reading("v2_mailbox_request").Shown!.Capture);
        Assert.NotEmpty(draft);
        Assert.Empty(Feed(new A350UplinkCallout(), Empty, Empty, draft, draft));
    }

    [Fact]
    public void Two_uplinks_are_said_in_order()
    {
        var status = Mailbox("status");
        var clearance = Mailbox("clearance");
        Assert.Equal(new[] { Status, Clearance },
            Feed(new A350UplinkCallout(), Empty, Empty, status, status, clearance, clearance, status, status, clearance, clearance));
    }

    private static IReadOnlyList<MfdLine> Counted(string uplink, string count) =>
        Mailbox(uplink).Select(l => l.Spoken == "MSG 3/3, white" ? l with { Spoken = count + ", white" } : l).ToList();

    // OMDB, 2026-12-25: the status uplink on the mailbox, MSG 1/2, and the clearance behind it: only the first was heard of.
    [Fact]
    public void An_uplink_behind_the_one_shown_is_counted_aloud_once()
    {
        var one = Mailbox("status").Where(l => l.Spoken != "MSG 3/3, white").ToList();
        var two = Counted("status", "MSG 1/2");
        Assert.Equal(new[] { Status, "Another ATC message, MSG 1/2" }, Feed(new A350UplinkCallout(), Empty, Empty, one, one, two, two, two));
        // Both at once: with the first.
        Assert.Equal(new[] { Status + ", MSG 1/2" }, Feed(new A350UplinkCallout(), Empty, Empty, two, two, two));
        // The pilot turns to the clearance, and back: read, and nothing new to count.
        Assert.Equal(new[] { Status + ", MSG 1/2", Clearance },
            Feed(new A350UplinkCallout(), Empty, Empty, two, two, Counted("clearance", "MSG 2/2"), Counted("clearance", "MSG 2/2"), two, two));
    }

    // Behind a request of the pilot's own, shown as they sent it: counted aloud too, and neither the request nor turning to another is news.
    [Fact]
    public void An_uplink_behind_the_pilots_own_request_is_counted_aloud()
    {
        IReadOnlyList<MfdLine> Request(string? count) => new[] { Text("2131Z TO VCBI, cyan"), Text("REQUEST CLEARANCE, white") }
            .Concat(count == null ? Array.Empty<MfdLine>() : new[] { Text(count + ", white") }).Append(Text("SENT, cyan")).Append(Button("CLOSE")).ToList();
        var one = Request(null);
        var two = Request("MSG 1/2");
        Assert.Equal(new[] { "Another ATC message, MSG 1/2", Clearance }, Feed(new A350UplinkCallout(), Empty, Empty, one, one, two, two, two,
            Counted("clearance", "MSG 2/2"), Counted("clearance", "MSG 2/2"), two, two));
    }

    // Two requests to one station within one minute draw one header: the other of them recalled is no message arriving.
    [Fact]
    public void Another_request_of_the_same_minute_is_no_new_message()
    {
        IReadOnlyList<MfdLine> Request(string body, string? count) => new[] { Text("2131Z TO VCBI, cyan"), Text(body + ", white") }
            .Concat(count == null ? Array.Empty<MfdLine>() : new[] { Text(count + ", white") }).Append(Text("SENT, cyan")).Append(Button("CLOSE")).ToList();
        var second = Request("REQUEST FL360", null);
        var first = Request("REQUEST CLEARANCE", "MSG 1/2");
        Assert.Empty(Feed(new A350UplinkCallout(), Empty, Empty, second, second, first, first, first));
    }

    [Fact]
    public void A_message_the_pilot_recalls_is_no_new_one()
    {
        var one = Mailbox("status").Where(l => l.Spoken != "MSG 3/3, white").ToList();
        var clearance = Mailbox("clearance").Where(l => l.Spoken != "MSG 3/3, white").ToList();
        var callout = new A350UplinkCallout();
        Assert.Equal(new[] { Status, Clearance }, Feed(callout, Empty, Empty, one, one, Empty, Empty, clearance, clearance));
        Assert.Empty(Feed(callout, Counted("status", "MSG 1/2"), Counted("status", "MSG 1/2")));
    }

    [Fact]
    public void An_answer_picked_on_an_uplink_said_does_not_say_it_again()
    {
        var clearance = Mailbox("clearance");
        var staged = Mailbox("wilco staged");
        Assert.Equal(new[] { Clearance }, Feed(new A350UplinkCallout(), Empty, Empty, clearance, clearance, staged, staged));
    }

    [Fact]
    public void The_same_uplink_on_another_page_is_not_said_again()
    {
        var status = Mailbox("status");
        var page2 = StatusPageTwo();
        Assert.Contains(page2, l => l.Spoken == "PGE 2/3, white");
        Assert.Contains(page2, l => l.Spoken == "MINS REQUEST NEW, white");
        Assert.Equal(new[] { Status }, Feed(new A350UplinkCallout(), Empty, Empty, status, status, page2, page2, status, status));
    }

    [Fact]
    public void An_unpowered_mailbox_says_nothing()
    {
        var callout = new A350UplinkCallout();
        var status = Mailbox("status");
        Feed(callout, Empty, Empty);
        Assert.Null(callout.Observe(status, powered: false, settling: false));
        Assert.Null(callout.Observe(status, powered: false, settling: false));
        // The baseline stayed: powered again, the uplink is still news.
        Assert.Equal(new[] { Status }, Feed(callout, status, status));
    }

    // Deferred 28: an unpowered read forgets the read before it, so two fresh reads are needed once power returns.
    [Fact]
    public void After_power_returns_two_fresh_reads_are_needed()
    {
        var callout = new A350UplinkCallout();
        var status = Mailbox("status");
        Assert.Empty(Feed(callout, Empty, Empty, status));
        Assert.Null(callout.Observe(status, powered: false, settling: false));
        Assert.Null(callout.Observe(status, powered: true, settling: false));
        Assert.Equal(Status, callout.Observe(status, powered: true, settling: false));
    }

    [Fact]
    public void Under_a_comma_decimal_culture_it_is_said_as_drawn()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var clearance = Mailbox("clearance");
            Assert.Equal(new[] { Clearance }, Feed(new A350UplinkCallout(), Empty, Empty, clearance, clearance));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    /// <summary>The definition's hook, read by read (null: the mailbox with nothing in it); what it said.</summary>
    private static List<string> Observe(IniBuildsA350Definition def, bool muted, params string?[] uplinks)
    {
        var said = new List<string>();
        foreach (var u in uplinks)
            def.ObserveMailbox(u == null ? Empty : Mailbox(u), powered: true, settling: false, _ => muted, said.Add);
        return said;
    }

    // The tick's mailbox is the system display's reading (MailboxOf): shown and lit, its lines, powered; dark or shown nowhere,
    // unpowered with no lines; no reading, one that could not be made, or a failed capture, no read at all (nothing changes).
    [Fact]
    public void The_mailbox_is_read_from_the_system_displays_reading()
    {
        var request = A350MailboxTests.Reading("v2_mailbox_request");
        var lit = IniBuildsA350Definition.MailboxOf(request)!.Value;
        Assert.True(lit.Powered);
        Assert.Equal(A350Mailbox.Read(request.Shown!.Capture), lit.Lines);
        Assert.Contains(lit.Lines, l => l.Spoken == "REQUEST PREDEP, on cyan");

        Assert.Equal((false, 0), Shape(IniBuildsA350Definition.MailboxOf(request with { Dark = true })));
        Assert.Equal((false, 0), Shape(IniBuildsA350Definition.MailboxOf(
            new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.On, false, A350ScreenReading.NotShown))));
        Assert.Equal((false, 0), Shape(IniBuildsA350Definition.MailboxOf(
            new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.Failed, true, null))));
        Assert.Null(IniBuildsA350Definition.MailboxOf(null));
        Assert.Null(IniBuildsA350Definition.MailboxOf(
            new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.Off, false, A350ScreenReading.Unreadable)));
        Assert.Null(IniBuildsA350Definition.MailboxOf(
            request with { Shown = request.Shown! with { Capture = request.Shown.Capture with { Error = "failed" } } }));

        static (bool, int) Shape((IReadOnlyList<MfdLine> Lines, bool Powered)? m) => (m!.Value.Powered, m.Value.Lines.Count);
    }

    // A dark system display is an unpowered mailbox: the read before it is forgotten, so two lit reads are needed again.
    [Fact]
    public void A_dark_system_display_reads_as_an_unpowered_mailbox()
    {
        var def = new IniBuildsA350Definition();
        var said = new List<string>();
        var empty = A350MailboxTests.Reading("v2_mailbox_empty");
        def.ObserveMailbox(empty, false, _ => false, said.Add);
        def.ObserveMailbox(empty, false, _ => false, said.Add);
        def.ObserveMailbox(StatusUplink, powered: true, settling: false, _ => false, said.Add);
        def.ObserveMailbox(empty with { Dark = true }, false, _ => false, said.Add);
        def.ObserveMailbox(StatusUplink, powered: true, settling: false, _ => false, said.Add);
        Assert.Empty(said);
        def.ObserveMailbox(StatusUplink, powered: true, settling: false, _ => false, said.Add);
        Assert.Equal(new[] { Status }, said);
    }

    [Fact]
    public void The_definition_says_a_new_uplink()
    {
        Assert.Equal(new[] { Status }, Observe(new IniBuildsA350Definition(), false, null, null, "status", "status"));
    }

    [Fact]
    public void A_muted_row_says_nothing()
    {
        var def = new IniBuildsA350Definition();
        Assert.Empty(Observe(def, true, null, null, "status", "status"));
        // Muted, it still followed the mailbox: ticked again, the uplink already shown is no news.
        Assert.Empty(Observe(def, false, "status", "status"));
    }

    [Fact]
    public void A_disposed_definition_says_nothing()
    {
        var def = new IniBuildsA350Definition();
        var said = Observe(def, false, null, null);
        def.Dispose();
        said.AddRange(Observe(def, false, "status", "status"));
        Assert.Empty(said);
    }

    [Fact]
    public void The_monitor_hands_each_good_draw_to_the_mailbox_reader()
    {
        var reads = new List<(bool Powered, bool Settling)>();
        using var monitor = new A350EcamMonitor(_ => false, _ => { }) { UnitRead = (_, powered, settling) => reads.Add((powered, settling)) };
        // The center upper unit as the monitor takes it (A350Ewd.Pair, plan v2-05 Task 9), from a 2.0.0 capture.
        var status = A350Ewd.Pair(new A350ScreenReading?[]
            { A350MailboxTests.EngineWarning("v2_mailbox_request"), A350MailboxTests.Reading("v2_mailbox_request") })!;
        monitor.Observe(status);
        monitor.Observe(null);
        monitor.Observe(status with { Error = "failed" });
        Assert.Equal(new[] { (true, false) }, reads);
        monitor.Rebaseline();
        monitor.Observe(status);
        Assert.Equal((true, true), reads[^1]);
    }

    [Fact]
    public void The_row_is_in_ctrl_m()
    {
        Assert.Equal("A350_ATC_UPLINK", A350UplinkCallout.Key);
        Assert.Contains((A350UplinkCallout.Key, "ATC uplink call-out"), A350CalloutRows.Datalink);
        var rows = MSFSBlindAssist.Forms.A350.A350MonitorManagerForm.BuildRows(new IniBuildsA350Definition().GetVariables());
        Assert.Contains(rows, r => r.Key == A350UplinkCallout.Key && r.Label == "ATC uplink call-out");
    }
}
