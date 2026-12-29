using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Tests.A350;

// Plan v2-10 Task 1: the app reads the A350 2.0.0 only, so nothing of 1.2.8 is left in its code, its tests or its fixtures: no
// fixture of the old aircraft (but the few a kept reader test still needs, each waiting for its 2.0.0 capture), no test asserting the
// old version, no 1.2.8 gauge ("EFIS", "CTR", "MFD") composed or asked for, no variable 2.0.0
// dropped. A code comment may still say what 1.2.8 did where that explains a 2.0.0 choice.
public class A350NoOldVersionTests
{
    private static string Root => ClaudeContextBudgetTests.RepoRoot();

    private static string Rel(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    /// <summary>This file, which names what it looks for.</summary>
    private const string Self = "tests/MSFSBlindAssist.Tests/A350/A350NoOldVersionTests.cs";

    /// <summary>The source files under <paramref name="dirs"/> (relative to the repository) with these extensions, build output,
    /// installed packages and this file left out.</summary>
    private static List<string> Sources(string[] dirs, params string[] extensions) =>
        dirs.Select(d => Path.Combine(Root, d)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !Rel(f).Split('/').Any(p => p is "bin" or "obj" or "node_modules") && Rel(f) != Self)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

    /// <summary>Each file's lines matching <paramref name="pattern"/>, as "file:line".</summary>
    private static List<string> Matches(IEnumerable<string> files, Regex pattern) =>
        files.SelectMany(f => File.ReadLines(f).Select((line, n) => (line, n))
                .Where(l => pattern.IsMatch(l.line)).Select(l => $"{Rel(f)}:{l.n + 1}"))
            .ToList();

    /// <summary>The 1.2.8 fixtures a kept reader test still reads, each with the 2.0.0 capture it waits for. Exact: an old-named
    /// fixture not listed fails, and so does a listed one that is gone.</summary>
    private static readonly Dictionary<string, string> Waiting = new(StringComparer.Ordinal)
    {
        // A350ReverserCalloutTests, A350EcamRowsTests, A350MemoHoldTests: the engine block's REV legends.
        ["p04_ctr_rev_approach.json"] = "the center upper unit on a 2.0.0 approach, reversers stowed",
        ["p04_ctr_rev_deployed.json"] = "the center upper unit on a 2.0.0 landing roll with both reversers deployed",
        ["p04_ctr_rev_stowed.json"] = "the center upper unit on the same roll after the reversers stowed",
        // A350PfdDisplayTests: a lit standby navigation display (on 2.0.0 the liveries flown so far have it not fitted).
        ["ground_SND.json"] = "the 2.0.0 standby navigation display fitted and lit",
        // A350BaroEntryRunTests: the ISIS on its own STD.
        ["sfd_isis_std_stand.json"] = "the 2.0.0 standby flight display on its own STD",
    };

    [Fact]
    public void No_fixture_has_a_1_2_8_name()
    {
        string dir = A350Fixtures.Dir;
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
            .Where(f => f != "variables-gone-in-2.0.0.txt").ToList();   // A350VanishedVariablesTests' list, no capture
        Assert.Contains(files, f => f.StartsWith("screens/", StringComparison.Ordinal));
        var screens = files.Where(f => f.StartsWith("screens/", StringComparison.Ordinal)).ToList();
        Assert.True(screens.All(f => f["screens/".Length..].StartsWith("v2_", StringComparison.Ordinal)),
            "screens/ holds a screen that is no 2.0.0 capture: " + string.Join(", ", screens.Where(f => !f["screens/".Length..].StartsWith("v2_", StringComparison.Ordinal))));

        var old = files.Except(screens).Where(f => !f.StartsWith("v2_", StringComparison.Ordinal)).ToList();
        var unlisted = old.Where(f => !Waiting.ContainsKey(f)).ToList();
        Assert.True(unlisted.Count == 0, "a 1.2.8 fixture (re-point its test to a v2_ capture and delete it, or list the 2.0.0 capture "
            + "it waits for in Waiting): " + string.Join(", ", unlisted));
        var gone = Waiting.Keys.Where(k => !old.Contains(k)).ToList();
        Assert.True(gone.Count == 0, "listed as waiting, but no such fixture any more (delete it from Waiting): " + string.Join(", ", gone));
    }

    [Fact]
    public void No_test_asserts_version_1_2_8()
    {
        var found = Matches(Sources(new[] { "tests/MSFSBlindAssist.Tests" }, ".cs"), new Regex("\"1\\.2\\.8[^\"]*\""));
        Assert.True(found.Count == 0, "a test names version 1.2.8: " + string.Join(", ", found));
    }

    [Fact]
    public void No_code_names_a_1_2_8_gauge()
    {
        // A unit's gauge asked for ("EFIS", 0), compared (gauge == "CTR") or composed; A350DisplayService.UnitGauges, which refuses
        // the three, lists them in braces and matches none of these.
        var asked = new Regex("\\(\\s*\"(EFIS|CTR|MFD)\"\\s*,\\s*[\\w.]+\\s*\\)|[=!]=\\s*\"(EFIS|CTR|MFD)\"|\\bA350LegacyGauge\\b|\\bSplitEfis\\b");
        var found = Matches(Sources(new[] { "MSFSBlindAssist" }, ".cs"), asked);
        Assert.True(found.Count == 0, "the app names a 1.2.8 gauge: " + string.Join(", ", found));
    }

    [Fact]
    public void No_source_names_a_vanished_variable()
    {
        var gone = A350VanishedVariablesTests.Gone();
        Assert.NotEmpty(gone);
        var pattern = new Regex("\\b(" + string.Join("|", gone.Select(Regex.Escape)) + ")\\b", RegexOptions.IgnoreCase);
        var found = Matches(Sources(new[] { "MSFSBlindAssist" }, ".cs", ".js", ".json", ".xml"), pattern);
        Assert.True(found.Count == 0, "names a variable 2.0.0 dropped: " + string.Join(", ", found));
    }

    [Fact]
    public void No_ois_fixture_is_from_1_2_8()
    {
        string dir = Path.Combine(Root, "tools", "a350-ois-test", "fixtures");
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).ToList();
        Assert.NotEmpty(files);
        // ois2_ the 2.0.0 OIS, fap_ the cabin panel, efb_ the tablet, du_ a display unit's own page (its crash window).
        string[] prefixes = { "ois2_", "fap_", "efb_", "du_" };
        var old = files.Where(f => !prefixes.Any(p => f.StartsWith(p, StringComparison.Ordinal))).ToList();
        Assert.True(old.Count == 0, "a web fixture that is no 2.0.0 capture: " + string.Join(", ", old));
    }
}
