using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// What the E/WD says on its own: each line that appears, with its colour, once two reads agree. The first
// agreed read after start is a baseline (nothing spoken); a cold-and-dark power-up then speaks the whole
// list as it comes up.
public class A350EcamAnnouncerTests
{
    private static A350EwdView View(params string[] lines) => new(
        Array.Empty<IReadOnlyList<DrawnCell>>(),
        lines.Select((l, i) =>
        {
            var parts = l.Split('|');
            return new EcamLine(new[] { new DrawnCell(parts[0], parts[1], 69, 313 + i * 36) }, 313 + i * 36, false, EcamBox.None);
        }).ToList(),
        Array.Empty<IReadOnlyList<DrawnCell>>(), Array.Empty<IReadOnlyList<DrawnCell>>(),
        lines.Length > 0);

    private static IReadOnlyList<string> Twice(A350EcamAnnouncer a, A350EwdView v)
    {
        Assert.Empty(a.Observe(v));   // the first read of a change is never spoken
        return Texts(a.Observe(v));
    }

    private static IReadOnlyList<string> Texts(IReadOnlyList<EcamSaid> said) => said.Select(s => s.Text).ToList();

    // The owner, 2026-11-16: ABN PROC had the call-outs say all 19 lines of the not-sensed list at once ("just the title"). A list
    // the pilot opens with a key (ABN PROC, DEFRD PROC) says its title, and its "NO ..." line when it is empty, which is all it
    // holds; its items stay in the window. A warning or caution that comes up meanwhile is said as ever.
    private static readonly string[] AbnList =
    {
        "ABNORMAL NOT-SENSED PROCEDURES|white", "SMOKE / FUMES|red", "EMER EVAC|red", "ENG|white", "RELIGHT IN FLT|amber",
    };

    [Fact]
    public void An_opened_list_says_its_title_alone()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("SEAT BELTS|green"));
        Assert.Equal(new[] { "ABNORMAL NOT-SENSED PROCEDURES, white" }, Twice(a, View(AbnList)));
        Assert.Empty(Twice(a, View(AbnList.Append("F/CTL|white").ToArray())));   // a line scrolled into view: still the list's
    }

    [Fact]
    public void An_opened_lists_items_that_agree_a_read_late_are_not_said()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("SEAT BELTS|green"));
        a.Observe(View(AbnList[0]));
        Assert.Equal(new[] { "ABNORMAL NOT-SENSED PROCEDURES, white" }, Texts(a.Observe(View(AbnList[0]))));
        a.Observe(View(AbnList));
        Assert.Empty(a.Observe(View(AbnList)));
    }

    // OTHH, 2026-12-26: the wheel turned up onto a procedure's first row draws its grey DEACTIVATE, which is no line while the cursor
    // is elsewhere. The Alt+E window says the row the cursor reached; the call-outs said it once more, as a new line.
    [Fact]
    public void The_grey_deactivate_the_cursor_reaches_is_no_new_line()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("ACTIVATE|white", "AUTO BRK: DO NOT USE|cyan"));
        Assert.Empty(Twice(a, View("ACTIVATE|white", "DEACTIVATE|grey", "AUTO BRK: DO NOT USE|cyan")));
        Assert.Equal(new[] { "DEACTIVATE, cyan" }, Twice(a, View("ACTIVATE|white", "DEACTIVATE|cyan")));   // at its end it is a line to do
    }

    [Fact]
    public void An_empty_deferred_list_says_its_title_and_that_it_is_empty()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("SEAT BELTS|green"));
        Assert.Equal(new[] { "DEFERRED PROCEDURES LIST, white", "NO DEFERRED PROCEDURES, grey" },
            Twice(a, View("DEFERRED PROCEDURES LIST|white", "NO DEFERRED PROCEDURES|grey")));
    }

    [Fact]
    public void A_warning_while_a_list_is_open_is_said()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View(AbnList));
        Assert.Equal(new[] { "ENG 1 FIRE, red" }, Twice(a, View(AbnList.Prepend("ENG 1 FIRE|red").ToArray())));
    }

    [Fact]
    public void The_first_agreed_read_is_a_silent_baseline()
    {
        var a = new A350EcamAnnouncer();
        Assert.Empty(Twice(a, View("SURV TCAS STBY|amber")));
    }

    [Fact]
    public void New_lines_speak_in_order_with_their_colours_and_once()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("SURV TCAS STBY|amber"));
        Assert.Equal(new[] { "APU EMER SHUTDOWN, amber", "APU MASTER SW OFF, cyan" },
            Twice(a, View("APU EMER SHUTDOWN|amber", "APU MASTER SW OFF|cyan", "SURV TCAS STBY|amber")));
        Assert.Empty(a.Observe(View("APU EMER SHUTDOWN|amber", "APU MASTER SW OFF|cyan", "SURV TCAS STBY|amber")));
    }

    [Fact]
    public void A_colour_change_is_a_new_line()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("APU MASTER SW OFF|cyan"));
        Assert.Equal(new[] { "APU MASTER SW OFF, white" }, Twice(a, View("APU MASTER SW OFF|white")));
    }

    // A memo back within 10 s is not said again (the owner's question 3, A350MemoHoldTests); after that it is.
    [Fact]
    public void A_line_that_returns_after_10_s_speaks_again()
    {
        var now = new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);
        var a = new A350EcamAnnouncer(() => now);
        Twice(a, View("PARK BRK|green"));
        Twice(a, View());
        now = now.AddSeconds(11);
        Assert.Equal(new[] { "PARK BRK, green" }, Twice(a, View("PARK BRK|green")));
    }

    [Fact]
    public void A_cold_and_dark_power_up_speaks_the_whole_list()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View());   // unpowered: the baseline is an empty E/WD
        Assert.Equal(new[] { "FWS FWS 1+2 & CPIOM FAULT, amber", "FUNCTIONS NOT AVAIL :, white" },
            Twice(a, View("FWS FWS 1+2 & CPIOM FAULT|amber", "FUNCTIONS NOT AVAIL :|white")));
    }

    [Fact]
    public void A_one_read_flicker_never_speaks()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("SURV TCAS STBY|amber"));
        Assert.Empty(a.Observe(View("SURV TCAS STBY|amber", "GARBAGE|red")));
        Assert.Empty(a.Observe(View("SURV TCAS STBY|amber")));
    }

    // Review 2026-10-29 (speech 6): the whole list had to agree, so one ticking line (a procedure's countdown) held back every
    // other: with reads a second apart a countdown never agrees, and new warnings went unsaid while it ran. Each line agrees
    // on its own, and a line changing only in its digits is the same line (a countdown), except a warning or a caution
    // (red, amber), whose digits say which engine or system it is.
    [Fact]
    public void A_ticking_line_holds_back_no_other_line()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("ANTI ICE|amber", "WAIT 40 S|cyan"));
        Assert.Empty(a.Observe(View("ANTI ICE|amber", "WAIT 39 S|cyan", "ENG 1 FIRE|red")));
        Assert.Equal(new[] { "ENG 1 FIRE, red" }, Texts(a.Observe(View("ANTI ICE|amber", "WAIT 38 S|cyan", "ENG 1 FIRE|red"))));
    }

    [Fact]
    public void A_ticking_line_is_not_said_again_as_it_ticks()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("WAIT 40 S|cyan"));
        Assert.Empty(Twice(a, View("WAIT 39 S|cyan")));
        Assert.Empty(Twice(a, View("WAIT 38 S|cyan")));
    }

    [Fact]
    public void A_warning_differing_from_another_only_in_a_digit_is_said()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("ENG 1 FIRE|red"));
        Assert.Equal(new[] { "ENG 2 FIRE, red" }, Twice(a, View("ENG 2 FIRE|red")));   // one replaced by the other
        Assert.Equal(new[] { "ENG 1 FIRE, red" }, Twice(a, View("ENG 1 FIRE|red", "ENG 2 FIRE|red")));
    }

    [Fact]
    public void A_second_line_differing_only_in_a_digit_is_said()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View("THR LEVER 1 IDLE|cyan"));
        Assert.Equal(new[] { "THR LEVER 2 IDLE, cyan" }, Twice(a, View("THR LEVER 1 IDLE|cyan", "THR LEVER 2 IDLE|cyan")));
    }

    // ---- Plan v2-05 Task 9: replayed on 2.0.0's own readings (Task 1's ecamwatch captures, live 2026-12-19), each read 0.5 s apart ----

    /// <summary>A 2.0.0 E/WD capture read as the monitor reads the bridge's pair (<see cref="A350Ewd.Read"/>).</summary>
    private static A350EwdView V2(string name) => A350Ewd.Read(A350DarkTests.UnitOf(name + ".json"));

    private sealed class Clocked
    {
        public DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        public readonly A350EcamAnnouncer Announcer;
        public Clocked() => Announcer = new A350EcamAnnouncer(() => Now);

        /// <summary>Each view read in turn, 0.5 s apart: what was said, in order.</summary>
        public List<string> Read(params A350EwdView[] views)
        {
            var said = new List<string>();
            foreach (var v in views)
            {
                said.AddRange(Texts(Announcer.Observe(v)));
                Now = Now.AddSeconds(0.5);
            }
            return said;
        }

        public List<string> Read(A350EwdView view, int times) => Read(Enumerable.Repeat(view, times).ToArray());
    }

    // GEN 1A tripped with three alerts up (watch_gen1a w02 then w03): the new caution, with the "..." of the procedure waiting under it,
    // is said once, the alerts already up not again.
    [Fact]
    public void A_new_warning_is_said_once()
    {
        var c = new Clocked();
        var before = V2("v2_ewd_gen1a_before");
        var queued = V2("v2_ewd_gen1a_queued");
        Assert.Empty(c.Read(before, 2));   // the baseline
        Assert.Equal(new[] { "ELEC GEN 1A FAULT, amber" }, c.Read(queued, 20));
    }

    // CLR pressed on the three alerts (alerts a0 then a1), said as they came up over the T.O memo: the red one, gone 4.5 s, is said
    // cleared; after the press MSFSBA sent, it is not. A line never said (the baseline's) is never said cleared.
    [Fact]
    public void A_cleared_line_is_said_cleared()
    {
        var memo = V2("v2_ewd_alerts_cleared_to_memo");
        var three = V2("v2_ewd_alerts_3");
        var cleared = V2("v2_ewd_alerts_after_clear_1");
        var c = new Clocked();
        c.Read(memo, 2);
        Assert.Contains("CONFIG SPEED BRAKES NOT RETRACTED, red", c.Read(three, 2));
        Assert.Equal(new[] { "CONFIG SPEED BRAKES NOT RETRACTED cleared" }, c.Read(cleared, 12));

        var pressed = new Clocked();
        pressed.Read(memo, 2);
        pressed.Read(three, 2);
        pressed.Announcer.NoteClearPress();
        Assert.Empty(pressed.Read(cleared, 12));

        var baseline = new Clocked();
        baseline.Read(three, 2);
        Assert.Empty(baseline.Read(cleared, 12));
    }

    // A line drawn on one read and gone on the next, on and on (as a flashing line draws), is one line: said once, never cleared while it
    // flashes. No 2.0.0 capture shows a flashing E/WD line yet: the flash is GEN 1A's caution there and gone, from w02 and w03.
    [Fact]
    public void A_flashing_line_is_one_line()
    {
        var c = new Clocked();
        var before = V2("v2_ewd_gen1a_before");
        var queued = V2("v2_ewd_gen1a_queued");
        c.Read(before, 2);
        Assert.Equal(new[] { "ELEC GEN 1A FAULT, amber" }, c.Read(queued, 2));
        var flashing = Enumerable.Range(0, 40).Select(i => i % 2 == 0 ? before : queued).ToArray();
        Assert.Empty(c.Read(flashing));
    }

    [Fact]
    public void Reset_makes_the_next_read_a_baseline()
    {
        var a = new A350EcamAnnouncer();
        Twice(a, View());
        a.Reset();
        Assert.Empty(Twice(a, View("PARK BRK|green")));
    }
}
