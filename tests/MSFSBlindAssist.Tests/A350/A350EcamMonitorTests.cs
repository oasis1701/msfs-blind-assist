using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

// The E/WD call-outs run in the background whether or not a window is open: the center upper unit's two screens read twice a second
// and handed over paired (A350Ewd.Pair), each new line spoken with its colour behind its Ctrl+M row (warnings, cautions, memos;
// A350EcamRowsTests), which Ctrl+E flips together (A380 parity). Plan v2-05 Task 9: on the 2.0.0's own readings (Task 1's ecamwatch
// captures), no 1.2.8 CTR gauge composed.
public class A350EcamMonitorTests
{
    /// <summary>A 2.0.0 E/WD capture as the bridge hands it (<see cref="A350DarkTests.UnitOf"/>).</summary>
    private static A350DrawCapture Unit(string name, bool engineDark = false, bool warningDark = false) =>
        A350DarkTests.UnitOf(name + ".json", engineDark, warningDark);

    private static readonly A350DrawCapture Dark = A350DarkTests.DarkUnit();

    // Three alerts up (live 2.0.0, 2026-12-19): the red CONFIG SPEED BRAKES NOT RETRACTED with its CLEAR, two amber cautions.
    private const string Alerts = "v2_ewd_alerts_3";
    private const string Speedbrakes = "CONFIG SPEED BRAKES NOT RETRACTED, red";

    /// <summary>What a fresh announcer says of <paramref name="name"/>'s E/WD powering up: the whole list, in order.</summary>
    private static IReadOnlyList<string> PowerUpList(string name)
    {
        var a = new A350EcamAnnouncer();
        var dark = A350Ewd.Read(Dark);
        a.Observe(dark);
        a.Observe(dark);
        var view = A350Ewd.Read(Unit(name));
        a.Observe(view);
        return a.Observe(view).Select(s => s.Text).ToList();
    }

    private static (A350EcamMonitor Monitor, List<string> Said, bool[] Muted) Make()
    {
        var said = new List<string>();
        var muted = new bool[1];
        return (new A350EcamMonitor(key => A350EcamMonitor.Rows.Any(r => r.Key == key) && muted[0], said.Add), said, muted);
    }

    /// <summary>The unit's draws handed over, as the display tick hands each one (<see cref="A350PfdMonitor.EcamDrawn"/>).</summary>
    private static void Ticks(A350EcamMonitor m, params A350DrawCapture?[] caps)
    {
        foreach (var c in caps) m.Observe(c);
    }

    // Review 2026-10-29 (engine M2): a draw handed over after the monitor was disposed (an aircraft switch mid-tick) spoke its new lines.
    // Nothing is said once disposed.
    [Fact]
    public void Nothing_is_said_once_disposed()
    {
        var (m, said, _) = Make();
        Ticks(m, Dark, Dark);
        m.Dispose();
        m.Observe(Unit(Alerts));
        m.Observe(Unit(Alerts));
        Assert.Empty(said);
    }

    [Fact]
    public void A_power_up_is_spoken_line_by_line_with_colours()
    {
        var (m, said, _) = Make();
        var alerts = Unit(Alerts);
        Ticks(m, Dark, Dark, alerts, alerts);
        Assert.Equal(PowerUpList(Alerts), said);
        Assert.Equal(Speedbrakes, said[0]);
        Assert.Contains("T.O SPEEDS NOT INSERTED, amber", said);
        Assert.Same(alerts, m.LatestCapture);
    }

    [Fact]
    public void Muted_it_says_nothing_but_keeps_up_with_the_display()
    {
        var (m, said, muted) = Make();
        muted[0] = true;
        var alerts = Unit(Alerts);
        var queued = Unit("v2_ewd_gen1a_queued");
        Ticks(m, Dark, Dark, alerts, alerts);
        Assert.Empty(said);
        muted[0] = false;
        Ticks(m, queued, queued);
        Assert.Equal(new[] { "ELEC GEN 1A FAULT, amber" }, said);   // never replayed after unmuting
    }

    // The Ctrl+M mutes are asked by key, as the PFD monitor asks its rows: the monitor asks for its own rows (and the old row, until
    // the split) and no other (a call-out another row owns can be muted apart from it), and only its own rows unticked silence it.
    [Fact]
    public void The_ecam_rows_mute_by_their_keys()
    {
        const string OtherRow = "A350_SOME_OTHER_ROW";
        var own = A350EcamMonitor.Rows.Select(r => r.Key).Append(A350EcamMonitor.OldMuteKey).Append(A350EcamMonitor.SplitDone).ToHashSet();
        var unticked = A350EcamMonitor.Rows.Select(r => r.Key).ToHashSet();
        var asked = new List<string>();
        var said = new List<string>();
        var m = new A350EcamMonitor(key => { asked.Add(key); return unticked.Contains(key); }, said.Add);
        var alerts = Unit(Alerts);
        var queued = Unit("v2_ewd_gen1a_queued");
        Ticks(m, Dark, Dark, alerts, alerts);
        Assert.Empty(said);                                      // its own row unticked: silent
        unticked.Clear();
        unticked.Add(OtherRow);
        Ticks(m, queued, queued);
        Assert.Contains("ELEC GEN 1A FAULT, amber", said);       // another row unticked: it still speaks
        Assert.NotEmpty(asked);
        Assert.All(asked, key => Assert.Contains(key, own));
    }

    // Review 2026-10-29 (speech 1): the call-outs were never re-baselined after a flight load, so each WD line flight B shows
    // that flight A lacked was spoken as new. After Rebaseline the new flight's E/WD is followed silently for
    // SettleAfterLoad from its first draw (it comes up as the flight loads), then speaks what changes from there.
    [Fact]
    public void After_a_flight_load_the_new_flights_lines_are_a_silent_baseline()
    {
        var now = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
        var said = new List<string>();
        var m = new A350EcamMonitor(_ => false, said.Add, () => now);
        var memo = Unit("v2_ewd_alerts_cleared_to_memo");
        var alerts = Unit(Alerts);
        var queued = Unit("v2_ewd_gen1a_queued");
        Ticks(m, Dark, Dark, memo, memo);   // flight A
        said.Clear();
        m.Rebaseline();
        Assert.Null(m.LatestCapture);                 // flight A's E/WD is not this flight's
        Ticks(m, Dark, Dark);             // flight B loading
        now += TimeSpan.FromSeconds(5);
        Ticks(m, alerts, alerts);         // flight B's E/WD comes up while it loads
        Assert.Empty(said);
        now += A350EcamMonitor.SettleAfterLoad;
        Ticks(m, queued, queued);
        Assert.Equal(new[] { "ELEC GEN 1A FAULT, amber" }, said);
    }

    // Review 2026-10-29 (readers I7): Alt+E and the SD line read the last capture whatever its age.
    [Fact]
    public void A_capture_older_than_its_age_is_no_capture()
    {
        var now = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
        var alerts = Unit(Alerts);
        var m = new A350EcamMonitor(_ => true, _ => { }, () => now);
        m.Observe(alerts);
        now += A350PfdMonitor.MaxAge;
        Assert.Same(alerts, m.LatestCapture);
        now += TimeSpan.FromSeconds(1);
        Assert.Null(m.LatestCapture);
    }

    [Fact]
    public void No_capture_or_a_failed_one_changes_nothing()
    {
        var (m, said, _) = Make();
        var alerts = Unit(Alerts);
        var failed = alerts with { Error = "failed" };
        Ticks(m, Dark, Dark, null, failed, alerts, failed, alerts);
        Assert.Equal(PowerUpList(Alerts), said);
    }

    // Plan v2-05 Task 9 (the review focus, kept from 1.2.8 on 2.0.0's own readings): the E/WD going dark at shutdown, both displays of
    // the center upper unit dark, calls nothing "cleared"; the repower speaks the list again, as a dark E/WD always gave it. A dark
    // system display alone (the warning display) beside a lit engine and warning display is read as a dark E/WD was: what was known is
    // kept, so no warning is called cleared, and none is said again when it comes back. No live capture of the app's dark pair exists
    // yet: the dark readings are built as the service gives them for a unit that is off.
    [Fact]
    public void A_dark_ewd_clears_nothing()
    {
        var now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var said = new List<string>();
        var m = new A350EcamMonitor(_ => false, said.Add, () => now);
        var alerts = Unit(Alerts);
        void Tick(A350DrawCapture c) { m.Observe(c); now += TimeSpan.FromSeconds(0.5); }
        Tick(Dark); Tick(Dark); Tick(alerts); Tick(alerts);
        Assert.Equal(PowerUpList(Alerts), said);
        said.Clear();

        // Shut down: both dark for fifteen seconds, three times the clearing delay.
        for (int t = 0; t < 30; t++) Tick(Dark);
        Assert.Empty(said);
        for (int t = 0; t < 30; t++) Tick(alerts);
        Assert.Equal(PowerUpList(Alerts), said);
        said.Clear();

        // The warning display alone dark: nothing cleared, nothing said again.
        for (int t = 0; t < 30; t++) Tick(Unit(Alerts, warningDark: true));
        for (int t = 0; t < 30; t++) Tick(alerts);
        Assert.Empty(said);
    }

    // A staggered power-up (one display lit a tick or more before the other): the list is still spoken once, not twice and not never.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_staggered_power_up_speaks_the_list_once(bool engineFirst)
    {
        var (m, said, _) = Make();
        var half = Unit(Alerts, engineDark: !engineFirst, warningDark: engineFirst);
        var alerts = Unit(Alerts);
        Ticks(m, Dark, Dark, half, half, alerts, alerts, alerts, alerts);
        Assert.Equal(PowerUpList(Alerts), said);
    }

    // The other way round: a dark engine and warning display costs the warnings nothing.
    [Fact]
    public void A_dark_engine_display_keeps_the_warnings_read()
    {
        var (m, said, _) = Make();
        Ticks(m, Dark, Dark, Unit(Alerts, engineDark: true), Unit(Alerts, engineDark: true));
        Assert.Equal(PowerUpList(Alerts), said);
    }

    // Plan v2-05 Task 9: the call-outs a muted row would say are never said, a line's "cleared" included, which goes through the row
    // the line was said under. Live 2.0.0 (2026-12-19): RCL ALL brings the three alerts back over the T.O memo and the memos.
    [Fact]
    public void A_muted_row_says_nothing()
    {
        var now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var said = new List<string>();
        var muted = new HashSet<string> { A350EcamMonitor.CautionsKey, A350EcamMonitor.MemosKey };
        var m = new A350EcamMonitor(muted.Contains, said.Add, () => now);
        var memo = Unit("v2_ewd_alerts_cleared_to_memo");
        var recalled = Unit("v2_ewd_rcl_all");
        void Tick(A350DrawCapture c) { m.Observe(c); now += TimeSpan.FromSeconds(0.5); }
        Tick(memo); Tick(memo);   // the baseline
        Tick(recalled); Tick(recalled);
        Assert.Equal(new[] { Speedbrakes }, said);   // the two cautions muted
        said.Clear();
        for (int t = 0; t < 14; t++) Tick(memo);   // the three go again: only the warning's "cleared" is said
        Assert.Equal(new[] { "CONFIG SPEED BRAKES NOT RETRACTED cleared" }, said);

        // The warnings muted too: nothing at all.
        said.Clear();
        muted.Add(A350EcamMonitor.WarningsKey);
        for (int t = 0; t < 2; t++) Tick(recalled);
        for (int t = 0; t < 14; t++) Tick(memo);
        Assert.Empty(said);
    }

    // Plan v2-05 Task 9: nothing composes the 1.2.8 "CTR" gauge any more: the E/WD, the SD, the status display
    // and the mailbox read the center upper unit's two screens in their own coordinates (A350Ewd.Read of A350Ewd.Pair).
    [Fact]
    public void Nothing_composes_a_CTR_gauge()
    {
        Assert.Contains("CTR", A350DisplayService.UnitGauges);   // still refused as a gauge to draw

        var root = A350Fixtures.Dir;
        while (!File.Exists(Path.Combine(root, "MSFSBlindAssist.sln"))) root = Path.GetDirectoryName(root)!;
        var asked = new Regex("\"CTR\"\\s*,\\s*0");
        var found = Directory.EnumerateFiles(Path.Combine(root, "MSFSBlindAssist"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Where(f => asked.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();
        Assert.Empty(found);
    }

    // The mailbox is drawn by the system display: the uplink call-out is handed it as dark while that display is dark, whatever the
    // engine and warning display shows.
    [Fact]
    public void The_mailbox_hand_off_is_dark_with_its_display()
    {
        var (m, _, _) = Make();
        var powered = new List<bool>();
        m.UnitRead = (_, p, _) => powered.Add(p);
        Ticks(m, Unit(Alerts), Unit(Alerts, warningDark: true), Unit(Alerts, engineDark: true));
        Assert.Equal(new[] { true, false, true }, powered);
    }

    // Review 3 (M12): Alt+E said a bare "Mailbox:" with nothing in it.
    [Fact]
    public void An_empty_mailbox_has_no_heading()
    {
        var text = A350EwdText.Build(A350Fixtures.Capture("v2_ewd_to_memo.json"));
        Assert.DoesNotContain("Mailbox:", text);
        Assert.Contains("Engine display:", text);
    }
}
