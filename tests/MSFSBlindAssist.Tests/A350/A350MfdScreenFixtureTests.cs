using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Screen fixtures: each side's MFD of every 2.0.0 MFD capture (v2_mfd_*, its own capture cut out of the unit's, A350MfdFixtures)
// turned into the plain screen model (A350MfdShapes.ToScreen, written by MfdScreenJson.Write) and checked in under
// Fixtures/screens/<capture name>.<side>.screen.json. The composition tests read these alone.
//
// To regenerate on purpose: set MSFSBA_WRITE_SCREENS=1 and run WriteScreens (it writes into the source tree, found through
// ClaudeContextBudgetTests.RepoRoot(); with the variable unset it writes nothing).
public class A350MfdScreenFixtureTests
{
    private static string ScreensDir => Path.Combine(A350Fixtures.Dir, "screens");

    /// <summary>Every 2.0.0 MFD capture that draws its MFDs (v2_mfd_dark draws none), by file name.</summary>
    public static IEnumerable<string> CaptureFiles() =>
        A350MfdFixtures.All().Where(n => A350MfdFixtures.Reading(n).Shown is not null).Select(n => n + ".json").ToList();

    /// <summary>The side's own capture of a capture file (<see cref="CaptureFiles"/>).</summary>
    private static A350DrawCapture Own(string file, int side) => A350MfdFixtures.Own(Path.GetFileNameWithoutExtension(file), side);

    public static IEnumerable<object[]> Cases() =>
        CaptureFiles().SelectMany(f => new[] { 0, 1 }.Select(side => new object[] { f, side }));

    private static string ScreenFile(string capture, int side) =>
        Path.Combine(ScreensDir, Path.GetFileNameWithoutExtension(capture) + "." + side + ".screen.json");

    // Line endings must not matter: git may rewrite them on checkout.
    private static string Lf(string s) => s.Replace("\r\n", "\n");

    [Fact]
    public void WriteScreens()
    {
        if (Environment.GetEnvironmentVariable("MSFSBA_WRITE_SCREENS") != "1") return;
        Directory.CreateDirectory(ScreensDir);
        foreach (var file in CaptureFiles())
            foreach (int side in new[] { 0, 1 })
                File.WriteAllText(ScreenFile(file, side), MfdScreenJson.Write(A350MfdShapes.ToScreen(Own(file, side), side)));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Lines_from_the_screen_fixture_equal_lines_from_the_capture(string file, int side)
    {
        var screen = MfdScreenJson.Read(File.ReadAllText(ScreenFile(file, side)));
        var fromScreen = A350MfdPage.Read(screen);
        var fromCapture = A350MfdShapes.ReadCapture(Own(file, side));
        Assert.Equal(fromCapture.Count, fromScreen.Count);
        for (int i = 0; i < fromCapture.Count; i++)
            Assert.True(fromCapture[i] == fromScreen[i], $"{file} side {side}, line {i}: capture {fromCapture[i]} but screen {fromScreen[i]}");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_list_from_the_screen_fixture_equals_the_list_from_the_capture(string file, int side)
    {
        var screen = MfdScreenJson.Read(File.ReadAllText(ScreenFile(file, side)));
        Assert.Equal(A350MfdShapes.ListOfCapture(Own(file, side)), A350MfdPage.ListOf(screen));
    }

    [Fact]
    public void Every_capture_has_its_screen_fixtures_and_no_other_file_is_there()
    {
        var expected = CaptureFiles()
            .SelectMany(f => new[] { 0, 1 }.Select(side => Path.GetFileName(ScreenFile(f, side))))
            .Order(StringComparer.Ordinal).ToList();
        var actual = Directory.Exists(ScreensDir)
            ? Directory.GetFileSystemEntries(ScreensDir).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToList()
            : new List<string>();
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_screen_fixtures_are_what_ToScreen_writes_today(string file, int side)
    {
        var written = MfdScreenJson.Write(A350MfdShapes.ToScreen(Own(file, side), side));
        Assert.Equal(Lf(written), Lf(File.ReadAllText(ScreenFile(file, side))));
    }

    private static readonly string[] EngineMembers = { "Ptr", "Ctx", "TextStart", "Shapes", "Frames" };

    [Theory]
    [MemberData(nameof(Cases))]
    public void No_screen_fixture_holds_an_engine_member(string file, int side)
    {
        string text = File.ReadAllText(ScreenFile(file, side));
        foreach (var name in EngineMembers)
            Assert.False(Regex.IsMatch(text, "\"" + name + "\"\\s*:"), $"{file} side {side} holds the member \"{name}\"");
        // Also as a parsed member name anywhere in the tree, in case of other spacing.
        using var doc = JsonDocument.Parse(text);
        Assert.Empty(MemberNames(doc.RootElement).Where(n => EngineMembers.Contains(n)));
    }

    private static IEnumerable<string> MemberNames(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject())
            {
                yield return p.Name;
                foreach (var n in MemberNames(p.Value)) yield return n;
            }
        else if (e.ValueKind == JsonValueKind.Array)
            foreach (var i in e.EnumerateArray())
                foreach (var n in MemberNames(i)) yield return n;
    }
}
