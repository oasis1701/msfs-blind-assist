using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Tests.A350;

// Plan v2-04 (D1): a PFD test reads the 2.0.0 PFD's own capture (a v2_ fixture), never a 1.2.8 draw. A test that waits for a state no
// 2.0.0 capture shows yet is skipped and names the v2_ fixture it waits for. Every A350Pfd*Tests.cs file is scanned (a future one too);
// a non-v2_ fixture name is allowed only where another reader than the PFD still needs it, named below with the task that removes it.
// An entry that matches nothing fails too, so the list shrinks as those tasks land.
public class A350PfdFixtureGuardTests
{
    /// <summary>(file, fixture name, why another reader needs it and the 2.0.0 capture it waits for). Plan v2-10 moved every other
    /// entry onto a 2.0.0 capture; A350NoOldVersionTests.Waiting holds the same file for every test.</summary>
    private static readonly (string File, string Name, string Reason)[] Allowed =
    {
        ("A350PfdDisplayTests.cs", "ground_SND", "the standby navigation display's dark wording: waits for a 2.0.0 SND fitted and lit"),
    };

    [Fact]
    public void No_a350_pfd_test_reads_a_1_2_8_capture_but_the_named_exemptions() => Scan();

    private static void Scan([CallerFilePath] string here = "")
    {
        string dir = Path.GetDirectoryName(here)!;
        var oldFixtures = Directory.GetFiles(Path.Combine(dir, "Fixtures"), "*.json").Select(Path.GetFileNameWithoutExtension)
            .Where(n => !n!.StartsWith("v2_", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var files = Directory.GetFiles(dir, "A350Pfd*Tests.cs").Select(Path.GetFileName)
            .Where(f => f != Path.GetFileName(here)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= 7, "the PFD test files were not found");
        var used = new HashSet<(string, string)>();
        var found = new List<string>();
        foreach (var file in files)
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(dir, file!)), "\"([A-Za-z0-9_]+)(?:\\.json)?\""))
            {
                string name = m.Groups[1].Value;
                if (!oldFixtures.Contains(name)) continue;
                if (Allowed.Any(a => a.File == file && a.Name == name)) used.Add((file!, name));
                else found.Add($"{file}: {name}");
            }
        Assert.True(found.Count == 0, "A PFD test names a 1.2.8 fixture (use a v2_ capture, skip with the capture it waits for, or list the "
            + "other reader that needs it in Allowed): " + string.Join(", ", found.Distinct()));
        var stale = Allowed.Where(a => !used.Contains((a.File, a.Name))).Select(a => $"{a.File}: {a.Name}").ToList();
        Assert.True(stale.Count == 0, "An exemption matches nothing any more (remove it): " + string.Join(", ", stale));
    }
}
