using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// Plan 28 Task 12 (D12): the E/WD's call-outs have three Ctrl+M rows, as on the Fenix: warnings (red in the main column), cautions
// (amber there, no red) and memos (every other line). The one old row's mute carries to the three once, and until it has, the old row
// still mutes all three. Ctrl+E flips the three together.
public class A350EcamRowsTests
{
    // The system display's own coordinates (2.0.0): the main column at x 69, the memo column at 417.
    private const float Main = 69, MemoColumn = 417;

    private static EcamLine Line(string text, string colour, float x, int row) =>
        new(new[] { new DrawnCell(text, colour, x, 313 + row * 36) }, 313 + row * 36, false, EcamBox.None);

    private static A350EwdView View(params EcamLine[] lines) => new(
        Array.Empty<IReadOnlyList<DrawnCell>>(), lines, Array.Empty<IReadOnlyList<DrawnCell>>(), Array.Empty<IReadOnlyList<DrawnCell>>(),
        lines.Length > 0);

    private static readonly A350DrawCapture Dark =
        new("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);

    /// <summary>The E/WD before take-off with the speed brakes out (2.0.0): a red warning, its cyan CLEAR (a memo), amber cautions.</summary>
    private static A350DrawCapture Mixed() => A350DarkTests.UnitOf("v2_ewd_alerts_3.json");

    private const string Warning = "CONFIG SPEED BRAKES NOT RETRACTED, red", Caution = "F/CTL PITCH TRIM/FMS/CG DISAGREE, amber",
        Memo = "CLEAR, cyan";

    /// <summary>What the mixed alerts say through a monitor whose unticked rows are <paramref name="disabled"/>.</summary>
    private static List<string> PowerUp(ICollection<string> disabled)
    {
        var said = new List<string>();
        var m = new A350EcamMonitor(disabled.Contains, said.Add);
        foreach (var cap in new[] { Dark, Dark, Mixed(), Mixed() }) m.Observe(cap);
        return said;
    }

    [Fact]
    public void A_red_line_is_a_warning_an_amber_one_a_caution_the_rest_memos()
    {
        var a = new A350EcamAnnouncer();
        var baseline = View(Line("SEAT BELTS", "green", Main, 0));
        a.Observe(baseline);
        a.Observe(baseline);
        var lines = View(Line("ENG 1 FIRE", "red", Main, 0), Line("HYD G SYS LO PR", "amber", Main, 1), Line("APU MASTER SW OFF", "cyan", Main, 2),
            Line("SEAT BELTS", "green", Main, 3), Line("WXR/PWS OFF", "amber", MemoColumn, 0), Line("LDG INHIBIT", "red", MemoColumn, 1));
        Assert.Empty(a.Observe(lines));
        Assert.Equal(new[]
        {
            new EcamSaid("ENG 1 FIRE, red", EcamRow.Warning, true),
            new EcamSaid("HYD G SYS LO PR, amber", EcamRow.Caution, false),
            new EcamSaid("APU MASTER SW OFF, cyan", EcamRow.Memo, false),
            new EcamSaid("WXR/PWS OFF, amber", EcamRow.Memo, false),       // amber in the memo column: a memo
            new EcamSaid("LDG INHIBIT, red", EcamRow.Memo, true),          // red in the memo column: a memo, still red
        }, a.Observe(lines));
    }

    [Fact]
    public void Each_row_mutes_its_own_lines()
    {
        var all = PowerUp(new List<string>());
        Assert.Contains(Warning, all);
        Assert.Contains(Caution, all);
        Assert.Contains(Memo, all);

        var noWarnings = PowerUp(new List<string> { A350EcamMonitor.WarningsKey });
        Assert.DoesNotContain(Warning, noWarnings);
        Assert.Contains(Caution, noWarnings);
        Assert.Contains(Memo, noWarnings);

        var noCautions = PowerUp(new List<string> { A350EcamMonitor.CautionsKey });
        Assert.Contains(Warning, noCautions);
        Assert.DoesNotContain(noCautions, l => l.EndsWith(", amber", StringComparison.Ordinal) && !l.Contains(", red", StringComparison.Ordinal));
        Assert.Contains(Memo, noCautions);

        var noMemos = PowerUp(new List<string> { A350EcamMonitor.MemosKey });
        Assert.Contains(Warning, noMemos);
        Assert.Contains(Caution, noMemos);
        Assert.DoesNotContain(Memo, noMemos);
        // Each line is on one row: muted by exactly one of the three.
        Assert.All(all, l => Assert.Equal(2, new[] { noWarnings, noCautions, noMemos }.Count(run => run.Contains(l))));
    }

    [Fact]
    public void The_old_row_unticked_unticks_all_three()
    {
        var disabled = new List<string> { A350EcamMonitor.OldMuteKey, "A350_SOME_OTHER_ROW" };
        A350EcamMonitor.SplitOldMute(disabled);
        foreach (var (key, _) in A350EcamMonitor.Rows) Assert.Contains(key, disabled);
        Assert.DoesNotContain(A350EcamMonitor.OldMuteKey, disabled);   // the old row goes
        Assert.Contains("A350_SOME_OTHER_ROW", disabled);
        Assert.Empty(PowerUp(disabled));

        // The old row left ticked: the split unticks nothing.
        var none = new List<string>();
        A350EcamMonitor.SplitOldMute(none);
        Assert.DoesNotContain(none, k => A350EcamMonitor.Rows.Any(r => r.Key == k));
        Assert.Contains(Memo, PowerUp(none));
    }

    [Fact]
    public void The_split_runs_once()
    {
        var disabled = new List<string> { A350EcamMonitor.OldMuteKey };
        A350EcamMonitor.SplitOldMute(disabled);
        Assert.Contains("A350_ECAM_WD_SPLIT", disabled);
        disabled.Remove(A350EcamMonitor.MemosKey);   // the pilot ticks the memos back
        disabled.Add(A350EcamMonitor.OldMuteKey);    // and an old settings file brings the old row back
        A350EcamMonitor.SplitOldMute(disabled);
        Assert.DoesNotContain(A350EcamMonitor.MemosKey, disabled);
        Assert.Contains(A350EcamMonitor.OldMuteKey, disabled);   // the split did not run again
        var said = PowerUp(disabled);
        Assert.Contains(Memo, said);                              // nor does the old row mute once it has run
        Assert.DoesNotContain(Warning, said);
    }

    [Fact]
    public void The_old_key_still_mutes_everything_before_the_split()
    {
        Assert.Empty(PowerUp(new List<string> { A350EcamMonitor.OldMuteKey }));
    }

    // Review of Task 12: the old row's fallback reached the reversers' own row, which it never held.
    [Fact]
    public void The_old_key_never_mutes_the_reversers()
    {
        var disabled = new List<string> { A350EcamMonitor.OldMuteKey };
        var said = new List<string>();
        var m = new A350EcamMonitor(disabled.Contains, said.Add);
        var approach = A350DarkTests.OldCtrUnit(A350Fixtures.Capture("p04_ctr_rev_approach.json"));
        var deployed = A350DarkTests.OldCtrUnit(A350Fixtures.Capture("p04_ctr_rev_deployed.json"));
        foreach (var cap in new[] { approach, approach, deployed, deployed }) m.Observe(cap);
        Assert.Equal(new[] { "Reverse green" }, said);   // the E/WD lines stay muted, the reversers speak
    }

    [Fact]
    public void Ctrl_e_unticks_all_three_and_ticks_them_again()
    {
        var disabled = new List<string>();
        Assert.False(A350EcamMonitor.Toggle(disabled));
        foreach (var (key, _) in A350EcamMonitor.Rows) Assert.Contains(key, disabled);
        Assert.True(A350EcamMonitor.Toggle(disabled));
        Assert.DoesNotContain(disabled, k => A350EcamMonitor.Rows.Any(r => r.Key == k));

        // One row unticked: Ctrl+E unticks the other two.
        var memosOff = new List<string> { A350EcamMonitor.MemosKey };
        Assert.False(A350EcamMonitor.Toggle(memosOff));
        foreach (var (key, _) in A350EcamMonitor.Rows) Assert.Contains(key, memosOff);

        // The old row unticked (E/WD off before the update): split first, so Ctrl+E turns all three on.
        var old = new List<string> { A350EcamMonitor.OldMuteKey };
        Assert.True(A350EcamMonitor.Toggle(old));
        Assert.DoesNotContain(A350EcamMonitor.OldMuteKey, old);
        Assert.DoesNotContain(old, k => A350EcamMonitor.Rows.Any(r => r.Key == k));

        Assert.Equal("E W D monitoring disabled", A350EcamMonitor.ToggleSpoken(false));
        Assert.Equal("E W D monitoring enabled", A350EcamMonitor.ToggleSpoken(true));
    }

    [Fact]
    public void Ctrl_m_lists_the_three_rows()
    {
        var rows = A350MonitorManagerForm.BuildRows(new Dictionary<string, SimVarDefinition>());
        Assert.DoesNotContain(rows, r => r.Key == A350EcamMonitor.OldMuteKey);
        int first = rows.FindIndex(r => r.Key == A350EcamMonitor.WarningsKey);
        Assert.Equal(new[] { ("A350_ECAM_WARNINGS", "E/WD warnings"), ("A350_ECAM_CAUTIONS", "E/WD cautions"), ("A350_ECAM_MEMOS", "E/WD memos") },
            rows.Skip(first).Take(3).Select(r => (r.Key, r.Label)));
        Assert.Equal(A350FmaAnnouncer.KeyFor(A350FmaAnnouncer.Columns[0]), rows[first + 3].Key);   // where the one row stood
    }
}
