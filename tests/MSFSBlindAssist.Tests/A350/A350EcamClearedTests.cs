using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// Plan 28 Task 12 (D12): a warning or caution the E/WD said that goes, and stays gone 4.5 s, is said "<its words> cleared", under its
// own row and queued. The reader sees only the drawn lines, so every going it can tell is something else says nothing: within 3 s of a
// CLR or EMER CANCEL press MSFSBA made ("Cleared, quiet after CLR", the owner), with a new warning or caution said during the hold (it
// may only have pushed the line off), while the E/WD is dark or a list the pilot opened is up, and for a line never said.
public class A350EcamClearedTests
{
    private const float Main = 69;   // the system display's own coordinates (2.0.0): the main column

    private DateTime _now = new(2026, 11, 24, 10, 0, 0, DateTimeKind.Utc);

    private static EcamLine Line(string text, string colour, int row = 0) =>
        new(new[] { new DrawnCell(text, colour, Main, 313 + row * 36) }, 313 + row * 36, false, EcamBox.None);

    private static A350EwdView View(params EcamLine[] lines) => View(true, lines);

    private static A350EwdView View(bool powered, params EcamLine[] lines) => new(
        Array.Empty<IReadOnlyList<DrawnCell>>(), lines, Array.Empty<IReadOnlyList<DrawnCell>>(), Array.Empty<IReadOnlyList<DrawnCell>>(),
        powered);

    private static readonly EcamLine Belts = Line("SEAT BELTS", "green", 3);
    private static readonly EcamLine Fire = Line("ENG 1 FIRE", "red");
    private static readonly EcamLine Hyd = Line("HYD G SYS LO PR", "amber", 1);

    /// <summary>Two reads of a view half a second apart, the time moved on first; everything both said.</summary>
    private List<EcamSaid> Twice(A350EcamAnnouncer a, A350EwdView view, double afterSeconds = 0.5)
    {
        _now = _now.AddSeconds(afterSeconds);
        var said = a.Observe(view).ToList();
        _now = _now.AddSeconds(0.5);
        said.AddRange(a.Observe(view));
        return said;
    }

    /// <summary>An announcer whose baseline is the memo alone, then has said <paramref name="alerts"/>.</summary>
    private A350EcamAnnouncer Said(params EcamLine[] alerts)
    {
        var a = new A350EcamAnnouncer(() => _now);
        Twice(a, View(Belts));
        Assert.Equal(alerts.Length, Twice(a, View(alerts.Append(Belts).ToArray())).Count);
        return a;
    }

    /// <summary>Reads of <paramref name="view"/> every half second for <paramref name="seconds"/>; everything said.</summary>
    private List<EcamSaid> Hold(A350EcamAnnouncer a, A350EwdView view, double seconds = 6)
    {
        var said = new List<EcamSaid>();
        for (double t = 0; t < seconds; t += 0.5)
        {
            _now = _now.AddSeconds(0.5);
            said.AddRange(a.Observe(view));
        }
        return said;
    }

    private static bool AnyCleared(IEnumerable<EcamSaid> said) => said.Any(s => s.Text.EndsWith(" cleared", StringComparison.Ordinal));

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void A_said_warning_gone_for_the_hold_is_cleared(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var a = Said(Fire, Hyd);
            Assert.Empty(Twice(a, View(Hyd, Belts)));   // ENG 1 FIRE gone, two reads agree: held
            _now = _now.AddSeconds(4);
            Assert.Empty(a.Observe(View(Hyd, Belts)));   // 4 s after the agreeing read: still held
            _now = _now.AddSeconds(0.5);
            Assert.Equal(new[] { new EcamSaid("ENG 1 FIRE cleared", EcamRow.Warning, false) }, a.Observe(View(Hyd, Belts)));
            Assert.Empty(Hold(a, View(Hyd, Belts)));     // once

            Twice(a, View(Belts));
            Assert.Equal(new[] { new EcamSaid("HYD G SYS LO PR cleared", EcamRow.Caution, false) }, Hold(a, View(Belts)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_memo_never_clears()
    {
        var a = Said(Line("APU AVAIL", "green", 1), Line("APU MASTER SW OFF", "cyan", 2));
        Assert.Empty(Twice(a, View(Belts)));
        Assert.Empty(Hold(a, View(Belts), 10));
    }

    [Fact]
    public void A_line_back_within_the_hold_says_nothing()
    {
        var a = Said(Fire);
        Twice(a, View(Belts));
        Assert.False(AnyCleared(Twice(a, View(Fire, Belts), afterSeconds: 2)));   // back (said again, as a warning always is)
        Assert.False(AnyCleared(Hold(a, View(Fire, Belts))));

        // Back for one read only: still not cleared.
        var b = Said(Fire);
        Twice(b, View(Belts));
        _now = _now.AddSeconds(1);
        b.Observe(View(Fire, Belts));
        Assert.False(AnyCleared(Hold(b, View(Belts), 10)));

        // Back in another color: the same words are back.
        var c = Said(Fire);
        Twice(c, View(Belts));
        Assert.False(AnyCleared(Twice(c, View(Line("ENG 1 FIRE", "amber"), Belts), afterSeconds: 1)));
        Assert.False(AnyCleared(Hold(c, View(Line("ENG 1 FIRE", "amber"), Belts), 10)));
    }

    [Fact]
    public void A_line_that_left_after_a_clr_press_says_nothing()
    {
        var a = Said(Fire);
        a.NoteClearPress();
        Assert.Empty(Twice(a, View(Belts), afterSeconds: 2.5));   // first seen gone 2.5 s after the press
        Assert.Empty(Hold(a, View(Belts), 10));

        // A going first seen more than 3 s after the press is the line's own.
        var b = Said(Fire);
        b.NoteClearPress();
        Twice(b, View(Belts), afterSeconds: 3.5);
        Assert.Equal(new[] { "ENG 1 FIRE cleared" }, Hold(b, View(Belts)).Select(s => s.Text));

        // So is one that went before the press.
        var c = Said(Fire);
        _now = _now.AddSeconds(0.5);
        c.Observe(View(Belts));
        _now = _now.AddSeconds(0.1);
        c.NoteClearPress();
        _now = _now.AddSeconds(0.5);
        c.Observe(View(Belts));
        Assert.Equal(new[] { "ENG 1 FIRE cleared" }, Hold(c, View(Belts)).Select(s => s.Text));
    }

    // The quiet's exact bound: first seen gone 3.0 s after the press says nothing, just after it is cleared.
    [Theory]
    [InlineData(3.0, false)]
    [InlineData(3.001, true)]
    public void The_quiet_after_a_clr_press_ends_at_3_s(double firstGoneAfter, bool cleared)
    {
        var a = Said(Fire);
        a.NoteClearPress();
        _now = _now.AddSeconds(firstGoneAfter);
        a.Observe(View(Belts));                 // first seen gone
        _now = _now.AddSeconds(0.5);
        a.Observe(View(Belts));                 // agreed
        Assert.Equal(cleared ? new[] { "ENG 1 FIRE cleared" } : Array.Empty<string>(), Hold(a, View(Belts)).Select(s => s.Text));
    }

    [Fact]
    public void A_line_pushed_off_by_a_new_warning_says_nothing()
    {
        var a = Said(Fire);
        Assert.Equal(new[] { "ENG 2 FIRE, red" }, Twice(a, View(Line("ENG 2 FIRE", "red"), Belts)).Select(s => s.Text));
        Assert.False(AnyCleared(Hold(a, View(Line("ENG 2 FIRE", "red"), Belts), 10)));

        // A caution that comes up during the hold.
        var b = Said(Fire);
        Twice(b, View(Belts));
        Assert.Equal(new[] { "HYD G SYS LO PR, amber" }, Twice(b, View(Hyd, Belts), afterSeconds: 2).Select(s => s.Text));
        Assert.False(AnyCleared(Hold(b, View(Hyd, Belts), 10)));

        // A memo that comes up during the hold pushes nothing off.
        var c = Said(Fire);
        Twice(c, View(Belts));
        Twice(c, View(Line("APU AVAIL", "green", 1), Belts), afterSeconds: 1);
        Assert.Equal(new[] { "ENG 1 FIRE cleared" }, Hold(c, View(Line("APU AVAIL", "green", 1), Belts)).Select(s => s.Text));
    }

    [Fact]
    public void A_dark_ewd_clears_nothing()
    {
        var a = Said(Fire);
        Assert.Empty(Twice(a, View(false)));   // power lost: every line goes
        Assert.Empty(Hold(a, View(false), 10));

        // Dark during the hold: the pending clear is dropped.
        var b = Said(Fire);
        Twice(b, View(Belts));
        Twice(b, View(false), afterSeconds: 1);
        Assert.False(AnyCleared(Hold(b, View(Belts), 10)));
    }

    [Fact]
    public void An_opened_list_clears_nothing()
    {
        var list = View(Line("ABNORMAL NOT-SENSED PROCEDURES", "white"), Line("SMOKE / FUMES", "red", 1), Line("EMER EVAC", "red", 2));
        var a = Said(Fire);
        Assert.False(AnyCleared(Twice(a, list)));
        Assert.False(AnyCleared(Hold(a, list, 10)));

        // Opened during the hold: the pending clear is dropped.
        var b = Said(Fire);
        Twice(b, View(Belts));
        Twice(b, list, afterSeconds: 1);
        Assert.False(AnyCleared(Hold(b, View(Belts), 10)));
    }

    [Fact]
    public void A_line_never_said_does_not_clear()
    {
        var a = new A350EcamAnnouncer(() => _now);
        Twice(a, View(Fire, Belts));   // in the baseline: never said
        Twice(a, View(Belts));
        Assert.Empty(Hold(a, View(Belts), 10));

        // Nor after a reset (a flight load).
        var b = Said(Fire);
        b.Reset();
        Twice(b, View(Fire, Belts));
        Twice(b, View(Belts));
        Assert.Empty(Hold(b, View(Belts), 10));

        // Nor one said while the call-outs settle after a flight load (never heard), through the monitor.
        var said = new List<string>();
        var m = new A350EcamMonitor(_ => false, said.Add, () => _now);
        var warning = Capture(withFire: true);
        var gone = Capture(withFire: false);
        m.Rebaseline();
        foreach (var cap in new[] { gone, gone, warning, warning })
        {
            _now = _now.AddSeconds(0.5);
            m.Observe(cap);
        }
        _now += A350EcamMonitor.SettleAfterLoad;
        for (int i = 0; i < 20; i++)
        {
            _now = _now.AddSeconds(0.5);
            m.Observe(gone);
        }
        Assert.Empty(said);
    }

    /// <summary>The E/WD before take-off with the speed brakes out (2.0.0), its red CONFIG warning up, or gone after its CLR (the next
    /// capture of the same sequence: its cautions stay), as the bridge hands it.</summary>
    private static A350DrawCapture Capture(bool withFire) =>
        A350DarkTests.UnitOf(withFire ? "v2_ewd_alerts_3.json" : "v2_ewd_alerts_after_clear_1.json");

    private const string Config = "CONFIG SPEED BRAKES NOT RETRACTED";

    private static readonly A350DrawCapture Dark =
        new("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);

    /// <summary>A monitor that has said the red CONFIG warning, with its speech and interrupts recorded.</summary>
    private A350EcamMonitor WarningSaid(Func<string, bool> muted, List<string> queued, List<string> interrupts)
    {
        var m = new A350EcamMonitor(muted, queued.Add, () => _now, interrupts.Add);
        foreach (var cap in new[] { Dark, Dark, Capture(withFire: true), Capture(withFire: true) })
        {
            _now = _now.AddSeconds(0.5);
            m.Observe(cap);
        }
        return m;
    }

    private void Reads(A350EcamMonitor m, A350DrawCapture cap, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _now = _now.AddSeconds(0.5);
            m.Observe(cap);
        }
    }

    [Fact]
    public void A_cleared_line_is_queued_behind_its_own_row()
    {
        var queued = new List<string>();
        var interrupts = new List<string>();
        var m = WarningSaid(_ => false, queued, interrupts);
        Assert.Equal(new[] { Config + ", red" }, interrupts);
        queued.Clear();
        Reads(m, Capture(withFire: false), 14);
        Assert.Equal(new[] { Config + " cleared" }, queued);   // queued, never an interrupt
        Assert.Single(interrupts);

        // Muted by the row it was said under: the warnings', not the cautions' or memos'.
        var disabled = new HashSet<string>();
        var muted = WarningSaid(disabled.Contains, queued = new List<string>(), interrupts = new List<string>());
        queued.Clear();
        disabled.Add(A350EcamMonitor.WarningsKey);
        Reads(muted, Capture(withFire: false), 14);
        Assert.Empty(queued);

        disabled.Clear();
        var other = WarningSaid(disabled.Contains, queued = new List<string>(), interrupts = new List<string>());
        queued.Clear();
        disabled.Add(A350EcamMonitor.CautionsKey);
        disabled.Add(A350EcamMonitor.MemosKey);
        Reads(other, Capture(withFire: false), 14);
        Assert.Equal(new[] { Config + " cleared" }, queued);
    }

    /// <summary>A definition whose sends go nowhere, its E/WD monitor <paramref name="ecam"/>.</summary>
    private IniBuildsA350Definition Definition(A350EcamMonitor ecam)
    {
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Cached = (_, _) => null,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Delay = _ => Task.CompletedTask,
            IsMuted = _ => false,
            Ecam = ecam,
        };
        def.Attach(new SimConnectManager(IntPtr.Zero));
        return def;
    }

    // The press is noticed whoever made it: the panel's write path (the panel, a window, a hotkey) and the First Officer's.
    [Theory]
    [InlineData("A350_ECAM_CLEAR_LEFT", false)]
    [InlineData("A350_ECAM_CLEAR_RIGHT", false)]
    [InlineData("A350_ECAM_EMER_CANCEL", false)]
    [InlineData("A350_ECAM_CLEAR_LEFT", true)]
    // The owner, 2026-11-26 ("Yes, quiet"): the C/L key validating a procedure's CLEAR line takes the alert off as CLR does.
    [InlineData("A350_ECAM_CHECKLIST_LEFT", false)]
    [InlineData("A350_ECAM_CHECKLIST_RIGHT", false)]
    [InlineData("A350_ECAM_CHECKLIST_LEFT", true)]
    [InlineData("A350_ECAM_CHECKLIST_RIGHT", true)]
    public void A_clr_press_from_any_origin_quiets_the_clear(string row, bool firstOfficer)
    {
        var queued = new List<string>();
        var m = WarningSaid(_ => false, queued, new List<string>());
        queued.Clear();
        var def = Definition(m);
        var sim = new SimConnectManager(IntPtr.Zero);
        if (firstOfficer)
            Assert.True(def.ApplyForFirstOfficer(row, 1, sim, new SpeechCapture()));
        else
            def.HandleUIVariableSet(row, 1, def.GetVariables()[row], sim, new SpeechCapture());
        Reads(m, Capture(withFire: false), 14);
        Assert.Empty(queued);
    }

    // A C/L press keeps quiet only a line that goes within ClearPressQuiet of it: gone 1 s after, nothing; gone 4 s after, cleared.
    [Theory]
    [InlineData(1.0, false)]
    [InlineData(4.0, true)]
    public void A_cl_press_quiets_only_a_line_gone_within_3_s(double goneAfter, bool cleared)
    {
        var queued = new List<string>();
        var m = WarningSaid(_ => false, queued, new List<string>());
        queued.Clear();
        var def = Definition(m);
        def.HandleUIVariableSet("A350_ECAM_CHECKLIST_LEFT", 1, def.GetVariables()["A350_ECAM_CHECKLIST_LEFT"], new SimConnectManager(IntPtr.Zero),
            new SpeechCapture());
        Reads(m, Capture(withFire: true), (int)(goneAfter / 0.5) - 1);   // still up until just before goneAfter
        Reads(m, Capture(withFire: false), 14);                          // first seen gone goneAfter s after the press
        Assert.Equal(cleared ? new[] { Config + " cleared" } : Array.Empty<string>(), queued);
    }

    [Fact]
    public void Another_ecam_key_does_not_quiet_the_clear()
    {
        var queued = new List<string>();
        var m = WarningSaid(_ => false, queued, new List<string>());
        queued.Clear();
        var def = Definition(m);
        def.HandleUIVariableSet("A350_ECAM_RCL_LAST", 1, def.GetVariables()["A350_ECAM_RCL_LAST"], new SimConnectManager(IntPtr.Zero), new SpeechCapture());
        Reads(m, Capture(withFire: false), 14);
        Assert.Equal(new[] { Config + " cleared" }, queued);
    }
}
