using System.Reflection;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Decision D4: no EFB or OIS window asks a Yes/No question of the app's own. Only a question the aircraft's own page shows
/// is presented (a pop-up or dialog, read with its own answers as buttons). A press whose target vanished before it landed
/// presses nothing and says so.
/// </summary>
public class A350NoOwnQuestionTests
{
    private static readonly string[] QuestionNames =
        { "AskYesNo", "QuestionBeforePress", "PressConfirmed", "QuestionGate", "PressQuestions", "PressGoesAhead", "StillAsked", "QuestionForClick" };

    [Fact]
    public void No_agent_script_sets_confirm()
    {
        string dir = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Resources");
        var files = Directory.GetFiles(dir, "coherent-*.js");
        Assert.NotEmpty(files);
        // An element given a `confirm` field: `confirm:` in an object literal, or `.confirm =`. A comment or a string that
        // reads the aircraft's own text does not count, so strip them first.
        var given = new Regex(@"(?<![\w$])confirm\s*:|\.confirm\s*=(?!=)");
        var found = new List<string>();
        foreach (var f in files)
        {
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                string code = StripCommentsAndStrings(lines[i]);
                if (given.IsMatch(code)) found.Add($"{Path.GetFileName(f)}:{i + 1}: {lines[i].Trim()}");
            }
        }
        Assert.True(found.Count == 0, "An agent script gives an element a question of the app's own (D4):\n" + string.Join("\n", found));
    }

    private static string StripCommentsAndStrings(string line)
    {
        var sb = new System.Text.StringBuilder();
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote != '\0')
            {
                if (c == '\\') i++;
                else if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
            sb.Append(c);
        }
        return sb.ToString();
    }

    [Fact]
    public void The_shell_has_no_question_of_its_own()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.DeclaredOnly;
        var types = new List<Type> { typeof(FbwEfbForm) };
        types.AddRange(typeof(FbwEfbForm).GetNestedTypes(all));
        var present = new List<string>();
        foreach (var t in types)
        {
            if (QuestionNames.Contains(t.Name)) present.Add(t.FullName!);
            foreach (var m in t.GetMembers(all))
                if (QuestionNames.Contains(m.Name)) present.Add(t.Name + "." + m.Name);
        }
        Assert.True(present.Count == 0, "The shell still has a question of its own (D4): " + string.Join(", ", present));

        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(),
            "MSFSBlindAssist", "Forms", "FBWA380", "FbwEfbForm.cs"));
        Assert.DoesNotContain("data-confirm", source);
        Assert.DoesNotContain("msg.confirm", source);
    }

    [Fact]
    public void A_press_on_a_moved_list_presses_nothing()
    {
        var live = new[] { 3, 4, 5 };
        Assert.True(FbwEfbForm.PressTargetStillListed(live, 4));
        Assert.False(FbwEfbForm.PressTargetStillListed(live, 9));
        Assert.False(FbwEfbForm.PressTargetStillListed(Array.Empty<int>(), 4));
    }

    [Fact]
    public void The_stale_press_check_is_off_unless_a_window_opts_in()
    {
        var live = new[] { 3, 4 };
        // Off (every window's default): a press on an idx the newest push no longer holds goes to the client, as before.
        Assert.True(FbwEfbForm.PressGoesOut(false, live, 9));
        // On (the A350 OIS): nothing is pressed.
        Assert.False(FbwEfbForm.PressGoesOut(true, live, 9));
        Assert.True(FbwEfbForm.PressGoesOut(true, live, 4));
    }

    [Fact]
    public void Only_the_A350_OIS_and_EFB_tablet_windows_are_built_with_the_check_on()
    {
        string root = ClaudeContextBudgetTests.RepoRoot();
        var sets = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(root, "MSFSBlindAssist"), "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || f.EndsWith("FbwEfbForm.cs")) continue;
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Contains("RefusesStalePress")) sets.Add(Path.GetFileName(f) + ":" + lines[i].Trim());
        }
        // The captain's and the first officer's OIS windows, both built by ShowA350OisDialog, and the EFB tablet's windows, both
        // built by one line of ShowA350EfbDialog (plan v2-08 Task 9: its agent re-stamps every index on each full scrape too);
        // nowhere else.
        Assert.Equal(3, sets.Count);
        Assert.All(sets, s => Assert.Contains("MainForm.Dialogs.cs", s));
        Assert.All(sets, s => Assert.Contains("RefusesStalePress = true", s));
        string dialogs = File.ReadAllText(Path.Combine(root, "MSFSBlindAssist", "MainForm.Dialogs.cs"));
        int start = dialogs.IndexOf("public void ShowA350OisDialog(bool firstOfficer)", StringComparison.Ordinal);
        int end = dialogs.IndexOf("/// <summary>The A350's FAP", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(dialogs[start..end], "RefusesStalePress").Count);
        start = dialogs.IndexOf("public void ShowA350EfbDialog(bool firstOfficer)", StringComparison.Ordinal);
        end = dialogs.IndexOf("private void ShowSimTabletDialog()", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(dialogs[start..end], "RefusesStalePress").Count);
    }

    [Fact]
    public void A_jump_changes_the_signature()
    {
        static string Sig(string? jump) => CoherentPmdgEfbClient.ElementsSignature("Panel",
            new[] { new CoherentPmdgEfbClient.ScrapeElement { idx = 1, text = "Next", jump = jump } });
        Assert.NotEqual(Sig(null), Sig("ois-tab:Next"));
    }

    [Fact]
    public void Jump_still_reaches_the_render_from_the_clients_push()
    {
        var jumper = new CoherentPmdgEfbClient.ScrapeElement { idx = 7, text = "Next", kind = "button", clickable = true, jump = "ofp:Routing" };
        var data = CoherentPmdgEfbClient.FlattenElements("OFP", new[] { jumper });
        Assert.Equal("ofp:Routing", data["items.0.jump"]);
        var parsed = FbwEfbForm.ParseElements(data);
        Assert.Equal("ofp:Routing", parsed[0].Jump);
        using var doc = System.Text.Json.JsonDocument.Parse(FbwEfbForm.RenderJson("OFP", parsed, false));
        var item = doc.RootElement.GetProperty("items")[0];
        Assert.Equal("ofp:Routing", item.GetProperty("jump").GetString());
        Assert.False(item.TryGetProperty("confirm", out _));
    }
}
