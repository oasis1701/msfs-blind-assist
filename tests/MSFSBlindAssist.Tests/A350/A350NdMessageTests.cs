using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28 Task 16 (D13): the ND's messages said as they appear and go. A message is a text of the captain's ND drawn red or amber
/// that is no UI element's own, no traffic, not the cross-track error and not in the vertical display's plot (every red and amber
/// text of 431 recorded displays, 2026-11-24: HDG and MAP NOT AVAIL red while the IRS aligns; TCAS, TCAS STBY, NAV
/// PRIMARY LOST, NAV ACCUR DOWNGRADED and WXR INOP amber; the DIR TO panel's amber buttons are no messages). Said once two reads
/// agree, red interrupting, amber queued, behind its own Ctrl+M row; the next-waypoint call-out beside it is unchanged.
/// </summary>
public class A350NdMessageTests
{
    private static readonly (string, string)[] None = Array.Empty<(string, string)>();
    private static readonly (string, string)[] Hdg = { ("HDG", "red") };
    private static readonly (string, string)[] HdgAndTcas = { ("HDG", "red"), ("TCAS", "amber") };

    /// <summary>The reads' clock: each read half a second after the one before (ruling R26: gone is said after 5 s away).</summary>
    private long _now = 1_000_000;

    private IReadOnlyList<(string Said, bool Red)> Read(A350NdMessageCallout c, (string, string)[] read, bool settling = false)
    {
        _now += 500;
        return c.Observe(read, settling, _now);
    }

    /// <summary>Each read in turn, not settling; every line said.</summary>
    private List<(string Said, bool Red)> Feed(A350NdMessageCallout c, params (string, string)[][] reads) =>
        reads.SelectMany(r => Read(c, r)).ToList();

    /// <summary>Reads of <paramref name="read"/> for <paramref name="ms"/>, a message gone long enough to be said so.</summary>
    private List<(string Said, bool Red)> Away(A350NdMessageCallout c, (string, string)[] read, int ms = A350NdMessageCallout.GoneAfterMs + 500) =>
        Feed(c, Enumerable.Repeat(read, ms / 500).ToArray());

    /// <summary>A call-out whose baseline is the ND with no message.</summary>
    private A350NdMessageCallout Baselined()
    {
        var c = new A350NdMessageCallout();
        Assert.Empty(Feed(c, None, None));
        return c;
    }

    [Fact]
    public void A_new_message_is_said_once_two_reads_agree()
    {
        var c = Baselined();
        Assert.Empty(Read(c, Hdg));
        Assert.Equal(new[] { ("ND message: HDG, red", true) }, Read(c, Hdg));
        Assert.Empty(Feed(c, Hdg, Hdg, Hdg));
        Assert.Empty(Feed(c, HdgAndTcas));
        Assert.Equal(new[] { ("ND message: TCAS, amber", false) }, Read(c, HdgAndTcas));

        // One torn read alone says nothing, either way.
        var torn = Baselined();
        Assert.Empty(Feed(torn, Hdg, None, None, Hdg, None, None));
    }

    [Fact]
    public void A_message_gone_is_said_once()
    {
        // Ruling R26: once it has stayed away 5 s (it said gone at the second read that agreed before).
        var c = Baselined();
        Feed(c, HdgAndTcas, HdgAndTcas);
        Assert.Empty(Read(c, Hdg));
        Assert.Equal(new[] { ("ND message gone: TCAS", false) }, Away(c, Hdg));
        Assert.Empty(Feed(c, Hdg, Hdg));
        Assert.Equal(new[] { ("ND message gone: HDG", false) }, Away(c, None));

        // Redrawn in another color, a message is said again in it, and is not gone.
        var amber = new[] { ("TCAS", "amber") };
        var red = new[] { ("TCAS", "red") };
        var recolored = Baselined();
        Feed(recolored, amber, amber);
        Assert.Equal(new[] { ("ND message: TCAS, red", true) }, Feed(recolored, red, red, red));
    }

    [Fact]
    public void The_first_read_is_the_baseline()
    {
        var fresh = new A350NdMessageCallout();
        // Taken silently, its going is said once it has stood UnheardGoesSilentlyMs (fix round 2): 31 s of reads first.
        Assert.Empty(Away(fresh, HdgAndTcas, 31000));
        Assert.Equal(new[] { ("ND message gone: TCAS", false) }, Away(fresh, Hdg));

        // The first two reads are the baseline whether they agree or not (deferred 23): what either draws is taken silently, and
        // a message drawn first after them is news.
        var unsettled = new A350NdMessageCallout();
        Assert.Empty(Feed(unsettled, None, Hdg, HdgAndTcas));
        Assert.Equal(new[] { ("ND message: TCAS, amber", false) }, Feed(unsettled, HdgAndTcas, HdgAndTcas));

        // So a text that alternates from the start never holds the baseline back: the next message is said.
        var alternating = new A350NdMessageCallout();
        var map = new[] { ("MAP NOT AVAIL", "red") };
        Assert.Empty(Feed(alternating, Hdg, map, Hdg, map));
        var withTcas = new[] { ("HDG", "red"), ("TCAS", "amber") };
        var mapWithTcas = new[] { ("MAP NOT AVAIL", "red"), ("TCAS", "amber") };
        Assert.Equal(new[] { ("ND message: TCAS, amber", false) }, Feed(alternating, withTcas, mapWithTcas, withTcas));

        // Every read while the call-outs settle after a flight load is the baseline too.
        var c = Baselined();
        Assert.Empty(Read(c, HdgAndTcas, settling: true));
        Assert.Empty(Read(c, HdgAndTcas, settling: true));
        Assert.Empty(Feed(c, HdgAndTcas, HdgAndTcas));
        Assert.Empty(Read(c, None, settling: true));
        Assert.Empty(Read(c, None, settling: true));
        Assert.Empty(Away(c, None));
    }

    [Fact]
    public void Mode_change_and_range_change_are_never_said()
    {
        var c = Baselined();
        var changes = new[] { ("MODE CHANGE", "amber"), ("RANGE CHANGE", "amber") };
        Assert.Empty(Feed(c, changes, changes, changes, None, None));
        var withHdg = new[] { ("MODE CHANGE", "red"), ("HDG", "red") };
        Assert.Equal(new[] { ("ND message: HDG, red", true) }, Feed(c, withHdg, withHdg));

        // Nor are they read from a draw.
        var aligning = Nd("v2_pfd_cpt_aligning");
        var drawn = aligning with
        {
            Texts = aligning.Texts.Concat(new[]
            {
                new DrawnText("MODE CHANGE", 330, 400, 330, 400, 0, A350Rgba.Of("amber")),
                new DrawnText("RANGE CHANGE", 330, 430, 330, 430, 0, A350Rgba.Of("amber")),
            }).ToList(),
        };
        Assert.DoesNotContain(A350GroundDisplays.NdMessages(drawn), m => m.Text.EndsWith(" CHANGE", StringComparison.Ordinal));
    }

    // ---- What the ND draws ----

    /// <summary>The ND's own capture in a whole inner unit capture (plan v2-04 Task 5).</summary>
    private static A350DrawCapture Nd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    // On 2.0.0 (plan v2-04 Task 5): the IRS aligning (HDG and MAP NOT AVAIL red); the stand at EDHI with the airport map and at 320 NM;
    // a terrain alert on the arrival (TERRAIN beside the radar's figures, TERR AHEAD over the map); the first officer's ND.
    [Theory]
    [InlineData("v2_pfd_cpt_aligning", "HDG, red|MAP NOT AVAIL, red|TCAS, amber|NAV ACCUR DOWNGRADED, amber")]
    [InlineData("v2_nd_cpt_arc_anf_2", "NAV ACCUR DOWNGRADED, amber")]
    [InlineData("v2_nd_cpt_arc_320", "NAV ACCUR DOWNGRADED, amber")]
    [InlineData("v2_pfd_cpt_flight_alt_star_2000", "TERR AHEAD, amber|TERRAIN, amber")]
    [InlineData("v2_nd_fo_arc_20", "NAV ACCUR DOWNGRADED, amber")]
    public void The_messages_are_read_from_the_nd_as_drawn(string fixture, string expected)
    {
        var messages = A350GroundDisplays.NdMessages(Nd(fixture));
        Assert.Equal(expected.Split('|'), messages.Select(m => $"{m.Text}, {m.Colour}"));
    }

    [Fact]
    public void Tcas_standby_in_flight_is_an_amber_message() =>
        Assert.Contains(A350GroundDisplays.NdMessages(Nd("v2_unit_inner_left_flight3_des_027")), m => m is { Text: "TCAS STBY", Colour: "amber" });

    [Theory(Skip = "needs a 2.0.0 capture: WXR INOP, the DIR TO panel's amber buttons")]
    [InlineData("v2_nd_cpt_arc_320_wxr_inop", "WXR INOP, amber|TCAS, amber|NAV ACCUR DOWNGRADED, amber")]
    [InlineData("v2_nd_cpt_dir_to_panel", "NAV ACCUR DOWNGRADED, amber")]           // the panel's amber ERASE, INSERT, TMPY and stars are buttons
    public void The_messages_not_yet_captured_on_2_0_0_are_read_as_drawn(string fixture, string expected)
    {
        var messages = A350GroundDisplays.NdMessages(Nd(fixture));
        Assert.Equal(expected.Split('|'), messages.Select(m => $"{m.Text}, {m.Colour}"));
    }

    // Final review M2: a figure drawn red or amber (a terrain elevation, say) is no message: a message holds a letter.
    [Fact]
    public void A_text_with_no_letter_is_no_message()
    {
        var aligning = Nd("v2_pfd_cpt_aligning");
        var figures = new[]
        {
            new DrawnText("2500", 300, 300, 300, 300, 0, A350Rgba.Of("red")),
            new DrawnText("120", 300, 340, 300, 340, 0, A350Rgba.Of("amber")),
        };
        var drawn = aligning with { Texts = aligning.Texts.Concat(figures).ToList() };
        Assert.Equal(A350GroundDisplays.NdMessages(aligning), A350GroundDisplays.NdMessages(drawn));
        // The terrain alert's grey figures under TERRAIN are no message either (v2_pfd_cpt_flight_alt_star_2000).
        Assert.DoesNotContain(A350GroundDisplays.NdMessages(Nd("v2_pfd_cpt_flight_alt_star_2000")), m => !m.Text.Any(char.IsLetter));
    }

    [Fact]
    public void The_panels_amber_buttons_are_no_messages()
    {
        var dirTo = Nd("v2_nd_fo_dirto_panel");
        Assert.Contains(dirTo.Texts, t => t.Text.Trim() == "ERASE" && t.ColourName == "amber");
        Assert.DoesNotContain(A350GroundDisplays.NdMessages(dirTo), m => m.Text is "ERASE" or "INSERT" or "TMPY" or "*");
    }

    [Fact]
    public void Traffic_and_the_vertical_display_are_no_messages()
    {
        // The fixtures' map labels, the waypoints and the ANF's taxiways, are drawn in other colors: no message among them (above).
        // An amber traffic target with its flight ID under it (a TA) is traffic, read as traffic, and no message.
        var arc = Nd("v2_nd_cpt_arc_320");
        DrawnText Amber(string text, float x, float y) => new(text, x, y, x, y, 0, A350Rgba.Of("amber"));
        var traffic = new[] { Amber("+05", 500, 400), Amber("IVAO", 474, 421), Amber("340", 474, 440), Amber("M", 476, 440) };
        var withTraffic = arc with { Texts = arc.Texts.Concat(traffic).ToList() };
        Assert.Contains(A350GroundDisplays.ReadNd(withTraffic), l => l.StartsWith("Traffic IVAO, 500 feet above", StringComparison.Ordinal));
        Assert.Equal(A350GroundDisplays.NdMessages(arc), A350GroundDisplays.NdMessages(withTraffic));

        // In the vertical display's plot, while the display is drawn, an amber text is the display's own.
        var stand = Nd("v2_nd_cpt_arc_20");
        Assert.Contains(A350GroundDisplays.ReadNd(stand), l => l.StartsWith("Vertical display range: ", StringComparison.Ordinal));
        var inPlot = stand with { Texts = stand.Texts.Append(Amber("DECEL", 400, 900)).ToList() };
        Assert.Equal(A350GroundDisplays.NdMessages(stand), A350GroundDisplays.NdMessages(inPlot));
    }

    // ---- The definition ----

    /// <summary>Everything said, in order: whether it went to speakNow, and the line.</summary>
    private sealed class Log : List<(bool Now, string Line)>
    {
        public void Queued(string line) => Add((false, line));
        public void Interrupt(string line) => Add((true, line));
    }

    /// <summary>The aligning ND with its red and amber texts gone: the ND with no message.</summary>
    private static A350DrawCapture Quiet(string fixture)
    {
        var cap = Nd(fixture);
        return cap with { Texts = cap.Texts.Where(t => t.ColourName is not ("red" or "amber")).ToList() };
    }

    /// <summary>The draws' clock, the definition's own (monotonic in the app): each draw half a second after the one before.</summary>
    private long _clock = 1_000_000;

    /// <summary>The draws handed in, in the air (the owner, 2026-11-26: the ND's messages are quiet on the ground; the definition's
    /// ground is true until a delivery says otherwise).</summary>
    private void Fly(IniBuildsA350Definition def, Func<string, bool> muted, Log log, params A350DrawCapture[] captures) =>
        Fly(def, muted, log, onGround: false, captures);

    private void Fly(IniBuildsA350Definition def, Func<string, bool> muted, Log log, bool onGround, params A350DrawCapture[] captures) =>
        Fly(def, muted, log, onGround, ndDark: false, captures);

    /// <summary>The draws handed in, in the air, with the ND's reading dark (<paramref name="ndDark"/>) or not.</summary>
    private void Fly(IniBuildsA350Definition def, Func<string, bool> muted, Log log, bool ndDark, A350DrawCapture first,
        params A350DrawCapture[] more) => Fly(def, muted, log, onGround: false, ndDark, more.Prepend(first).ToArray());

    private void Fly(IniBuildsA350Definition def, Func<string, bool> muted, Log log, bool onGround, bool ndDark, A350DrawCapture[] captures)
    {
        def.ProcessSimVarUpdate("SIM_ON_GROUND", onGround ? 1 : 0, new SpeechCapture());
        def.Clock = () => _clock;
        foreach (var capture in captures)
        {
            _clock += 500;
            def.ObserveCaptainNd(capture, DateTime.UtcNow, settling: false, muted, log.Queued, log.Interrupt, ndDark);
        }
    }

    private static readonly string[] Aligning =
    {
        "ND message: HDG, red", "ND message: MAP NOT AVAIL, red", "ND message: TCAS, amber", "ND message: NAV ACCUR DOWNGRADED, amber",
    };

    [Fact]
    public void A_red_message_interrupts_and_an_amber_one_is_queued()
    {
        // In the air (on the ground they are quiet since 2026-11-26: A350NdMessageGroundTests).
        var log = new Log();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        var aligning = Nd("v2_pfd_cpt_aligning");
        Fly(new IniBuildsA350Definition(), _ => false, log, quiet, quiet, aligning, aligning, aligning);
        Assert.Equal(new[] { (true, Aligning[0]), (true, Aligning[1]), (false, Aligning[2]), (false, Aligning[3]) }, log);

        // Gone, each is queued, once away 5 s (ruling R26), after the baseline's messages stood 30 s (fix round 2).
        var gone = new Log();
        var def = new IniBuildsA350Definition();
        Fly(def, _ => false, gone, Enumerable.Repeat(aligning, 64).Concat(Enumerable.Repeat(quiet, 12)).ToArray());
        Assert.Equal(new[] { "ND message gone: HDG", "ND message gone: MAP NOT AVAIL", "ND message gone: TCAS", "ND message gone: NAV ACCUR DOWNGRADED" },
            gone.Select(l => l.Line));
        Assert.All(gone, l => Assert.False(l.Now));
    }

    [Fact]
    public void The_messages_are_said_as_drawn_under_a_comma_decimal_culture()
    {
        var log = TestCulture.Run("de-DE", () =>
        {
            var l = new Log();
            var quiet = Quiet("v2_pfd_cpt_aligning");
            var aligning = Nd("v2_pfd_cpt_aligning");
            Fly(new IniBuildsA350Definition(), _ => false, l, quiet, quiet, aligning, aligning);
            return l;
        });
        Assert.Equal(Aligning, log.Select(l => l.Line));
    }

    [Fact]
    public void While_settling_the_definition_says_no_message()
    {
        var said = new List<string>();
        var def = new IniBuildsA350Definition();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        var aligning = Nd("v2_pfd_cpt_aligning");
        foreach (var (cap, settling) in new[] { (quiet, false), (quiet, false), (aligning, true), (aligning, true), (aligning, false), (aligning, false) })
            def.ObserveCaptainNd(cap, DateTime.UtcNow, settling, _ => false, said.Add, said.Add);
        Assert.Empty(said);
    }

    [Fact]
    public void A_muted_row_says_nothing()
    {
        var log = new Log();
        var def = new IniBuildsA350Definition();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        var aligning = Nd("v2_pfd_cpt_aligning");
        Fly(def, key => key == A350NdMessageCallout.Key, log, quiet, quiet, aligning, aligning);
        Assert.Empty(log);
        // Muted, it still followed the ND: ticked again, the messages already shown are no news.
        Fly(def, _ => false, log, aligning, aligning);
        Assert.Empty(log);
    }

    // Final review M1: a dark captain's ND is unread: what was known is kept and nothing is said, neither as it goes dark (no
    // "gone" line) nor as it comes back with the same messages.
    [Fact]
    public void A_dark_nd_is_unread()
    {
        var def = new IniBuildsA350Definition();
        def.Attach(new SimConnectManager(IntPtr.Zero));
        var log = new Log();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        var aligning = Nd("v2_pfd_cpt_aligning");
        Fly(def, _ => false, log, quiet, quiet, aligning, aligning);
        Assert.Equal(Aligning, log.Select(l => l.Line));

        log.Clear();
        Fly(def, _ => false, log, ndDark: true, quiet, quiet, quiet);   // plan v2-01: the ND's reading says it is dark
        Assert.Empty(log);
        Fly(def, _ => false, log, aligning, aligning, aligning);
        Assert.Empty(log);
    }

    [Fact]
    public void A_disposed_definition_says_no_message()
    {
        var log = new Log();
        var def = new IniBuildsA350Definition();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        Fly(def, _ => false, log, quiet, quiet);
        def.Dispose();
        var aligning = Nd("v2_pfd_cpt_aligning");
        Fly(def, _ => false, log, aligning, aligning);
        Assert.Empty(log);
    }

    [Fact]
    public void The_next_waypoint_is_said_as_before()
    {
        // The climb out of OMDB (2026-12-24): TO DB570, then DB586.
        A350DrawCapture[] Route() => new[] { "v2_unit_inner_left_flight1_066", "v2_unit_inner_left_flight1_066", "v2_unit_inner_left_flight1_076", "v2_unit_inner_left_flight1_076" }
            .Select(Nd).ToArray();

        // In the air, with the messages' row muted, exactly what it said before (with the distance and ETA since the owner's fixes,
        // 2026-11-25, F5).
        const string Db586 = "Next waypoint DB586, 6.7 nautical miles, 12:09";
        var airborne = new IniBuildsA350Definition();
        airborne.ProcessSimVarUpdate("SIM_ON_GROUND", 0, new SpeechCapture());
        var log = new Log();
        Fly(airborne, key => key == A350NdMessageCallout.Key, log, Route());
        Assert.Equal(new[] { (false, Db586) }, log);

        // With it ticked, the waypoint is still said once and queued, the messages beside it.
        var both = new IniBuildsA350Definition();
        both.ProcessSimVarUpdate("SIM_ON_GROUND", 0, new SpeechCapture());
        var all = new Log();
        Fly(both, _ => false, all, Route());
        Assert.Single(all, l => l.Line.StartsWith("Next waypoint ", StringComparison.Ordinal));
        Assert.Contains((false, Db586), all);
        Assert.All(all.Where(l => !l.Line.StartsWith("Next waypoint ", StringComparison.Ordinal)),
            l => Assert.StartsWith("ND message", l.Line, StringComparison.Ordinal));

        // On the ground the waypoint stays quiet, and since 2026-11-26 the messages do too (the owner: "Yes, quiet on ground").
        var ground = new Log();
        var quiet = Quiet("v2_pfd_cpt_aligning");
        var aligning = Nd("v2_pfd_cpt_aligning");
        Fly(new IniBuildsA350Definition(), _ => false, ground, onGround: true, Route().Concat(new[] { quiet, quiet, aligning, aligning }).ToArray());
        Assert.Empty(ground);
    }

    [Fact]
    public void Its_row_is_in_ctrl_m()
    {
        Assert.Equal("A350_ND_MESSAGES", A350NdMessageCallout.Key);
        Assert.Contains((A350NdMessageCallout.Key, "ND messages"), A350CalloutRows.Nd);
        var rows = MSFSBlindAssist.Forms.A350.A350MonitorManagerForm.BuildRows(new IniBuildsA350Definition().GetVariables());
        Assert.Contains(rows, r => r.Key == A350NdMessageCallout.Key && r.Label == "ND messages");
    }
}
