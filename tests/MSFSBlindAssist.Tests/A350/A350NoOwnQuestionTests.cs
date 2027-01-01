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

    private static List<FbwEfbForm.EFBElement> Newest(params (int Idx, string Key)[] items) =>
        items.Select((it, i) => new FbwEfbForm.EFBElement { Index = i, AgentIdx = it.Idx, Key = it.Key, Text = "Item", Clickable = true }).ToList();

    [Fact]
    public void A_press_on_a_moved_list_presses_nothing()
    {
        var newest = Newest((3, ""), (4, ""), (5, ""));
        Assert.True(FbwEfbForm.PressTargetStillListed(newest, 4, null));
        Assert.False(FbwEfbForm.PressTargetStillListed(newest, 9, null));
        Assert.False(FbwEfbForm.PressTargetStillListed(Newest(), 4, ""));
    }

    // Review of PR 392: the agents number the items from 1 on every full read, so Back's number (3) can name a question's START by
    // the time the press lands. The item's key says which control was meant, wherever the page holds it now.
    [Fact]
    public void A_press_counts_as_listed_by_its_items_key_not_by_its_number()
    {
        var question = Newest((1, "dialog-button:CANCEL"), (2, "dialog-button:START"), (3, "dialog-button:HELP"));
        Assert.False(FbwEfbForm.PressTargetStillListed(question, 3, "header:back"));
        // Numbered again, the same control: the agent finds it by its key.
        Assert.True(FbwEfbForm.PressTargetStillListed(Newest((1, "alert"), (4, "header:back")), 3, "header:back"));
    }

    [Fact]
    public void The_stale_press_check_is_off_unless_a_window_opts_in()
    {
        var newest = Newest((3, "a"), (4, "b"));
        // Off (every window's default): a press on an idx the newest push no longer holds goes to the client, as before.
        Assert.True(FbwEfbForm.PressGoesOut(false, newest, 9, "gone"));
        // On (the A350's OIS, tablet and FAP): nothing is pressed.
        Assert.False(FbwEfbForm.PressGoesOut(true, newest, 9, null));
        Assert.False(FbwEfbForm.PressGoesOut(true, newest, 4, "gone"));
        Assert.True(FbwEfbForm.PressGoesOut(true, newest, 4, "b"));
    }

    [Fact]
    public void A_set_whose_item_the_newest_push_no_longer_holds_is_refused_by_its_key()
    {
        var newest = Newest((5, "dropdown:Mode"));
        Assert.Null(FbwEfbForm.SetRefusal(secret: false, newest, 5, "Mode", "dropdown:Mode"));
        Assert.Null(FbwEfbForm.SetRefusal(secret: false, newest, 2, "Mode", "dropdown:Mode"));   // numbered again
        Assert.Equal("The page changed, nothing was set.", FbwEfbForm.SetRefusal(secret: false, newest, 5, "Baro", "dropdown:Baro"));
        // A window that sends no key: as before.
        Assert.Null(FbwEfbForm.SetRefusal(secret: false, newest, 9, "Baro"));
    }

    [Fact]
    public void A_secret_set_goes_only_to_the_secret_box_it_was_typed_into()
    {
        var newest = Newest((5, "field:Hoppie"), (6, "field:SimBrief"));
        foreach (var e in newest) e.Secret = true;
        Assert.Null(FbwEfbForm.SetRefusal(secret: true, newest, 5, "SimBrief", "field:SimBrief"));      // numbered again: the same box
        Assert.Equal("Say Intentions was not taken", FbwEfbForm.SetRefusal(secret: true, newest, 5, "Say Intentions", "field:Say Intentions"));
        newest[1].Secret = false;   // the box is no secret one any more
        Assert.Equal("SimBrief was not taken", FbwEfbForm.SetRefusal(secret: true, newest, 6, "SimBrief", "field:SimBrief"));
    }

    [Fact]
    public void The_items_key_travels_with_the_press_and_the_set_only_where_a_window_sends_it()
    {
        var client = CoherentPmdgEfbClient.ForA350Efb(false);
        const string agent = "window.__MSFSBA_A350_EFB && __MSFSBA_A350_EFB.";
        Assert.Equal(agent + "clickElement(3,\"header:back\")",
            client.BuildCommandExpression("click_display_element", FbwEfbForm.PressPayload("3", "header:back")));
        Assert.Equal(agent + "clickElement(3)", client.BuildCommandExpression("click_display_element", FbwEfbForm.PressPayload("3", null)));
        Assert.Equal(agent + "setValue(5,\"20\",false,\"field:QNH\")",
            client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "20", "text", secret: false, "field:QNH")));
        Assert.Equal(agent + "setValue(5,\"MADEUP7\",true,\"field:ID\")",
            client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "MADEUP7", "text", secret: true, "field:ID")));
        Assert.False(FbwEfbForm.PressPayload("3", "").ContainsKey("key"));
        Assert.False(FbwEfbForm.SetPayload("5", "20", "text", secret: false).ContainsKey("key"));
    }

    [Fact]
    public void The_page_is_asked_for_the_keys_only_in_a_window_that_checks()
    {
        var page = Newest((3, "header:back"));
        using var asked = System.Text.Json.JsonDocument.Parse(FbwEfbForm.RenderJson("P", page, true, gated: false, checkKey: true));
        Assert.True(asked.RootElement.GetProperty("checkKey").GetBoolean());
        Assert.True(asked.RootElement.GetProperty("focus").GetBoolean());
        using var plain = System.Text.Json.JsonDocument.Parse(FbwEfbForm.RenderJson("P", page, true));
        Assert.False(plain.RootElement.TryGetProperty("checkKey", out _));
    }

    // The agent refuses the press itself when the page changed after the newest push: its answer comes back to the window, which says
    // it, and the next poll gives the window the page as it is.
    [Theory]
    [InlineData("click_display_element", "The page changed, nothing was pressed.")]
    [InlineData("set_element_value", "The page changed, nothing was set.")]
    public void A_press_the_agent_refuses_as_stale_comes_back_to_the_window(string command, string said)
    {
        var saved = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);   // the client raises its pushes at once, with no window's thread to post to
        var client = CoherentPmdgEfbClient.ForA350Efb(false);
        SynchronizationContext.SetSynchronizationContext(saved);
        var got = new List<EFBStateUpdateEventArgs>();
        client.StateUpdated += (_, e) => got.Add(e);
        client.TakeCommandAnswer(command, "ok");
        client.TakeCommandAnswer(command, "missing");
        client.TakeCommandAnswer(command, "");
        Assert.Empty(got);
        client.TakeCommandAnswer(command, "stale");
        var refused = Assert.Single(got);
        Assert.Equal(CoherentPmdgEfbClient.StalePressType, refused.Type);
        Assert.Equal(said, FbwEfbForm.StaleSaid(refused.Data));
    }

    // SOURCE SCANS, not runs: a window cannot be built in a test. Each of the window's presses and sets, in the browser view and the
    // list view, passes its item's key on.
    [Fact]
    public void Every_press_and_set_of_the_window_sends_its_items_key()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Forms", "FBWA380", "FbwEfbForm.cs"));
        var sends = Regex.Matches(source, "EnqueueCommand\\(\"(click_display_element|set_element_value)\",[^;]*;", RegexOptions.Singleline);
        Assert.Equal(4, sends.Count);   // the one send of a press (both views), and the browser view's and the list view's sets
        Assert.All(sends, (Match m) => Assert.Matches(@"KeyToSend\(|, key[,)]", m.Value));
        Assert.Contains("if (PressTargetPresent(clickIdx, key)) SendClick(idx, key);", source);
        Assert.Contains("SendClick(pressIdx.ToString(), r.ItemKey);", source);
    }

    [Fact]
    public void Only_the_A350_OIS_EFB_tablet_and_FAP_windows_are_built_with_the_check_on()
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
        // built by one line of ShowA350EfbDialog (plan v2-08 Task 9: its agent re-stamps every index on each full scrape too), and
        // the FAP's window (review of PR 392: its agent does the same); nowhere else.
        Assert.Equal(4, sets.Count);
        Assert.All(sets, s => Assert.Contains("MainForm.Dialogs.cs", s));
        Assert.All(sets, s => Assert.Contains("RefusesStalePress = true", s));
        string dialogs = File.ReadAllText(Path.Combine(root, "MSFSBlindAssist", "MainForm.Dialogs.cs"));
        int start = dialogs.IndexOf("public void ShowA350OisDialog(bool firstOfficer)", StringComparison.Ordinal);
        int end = dialogs.IndexOf("/// <summary>The A350's FAP", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(dialogs[start..end], "RefusesStalePress").Count);
        start = dialogs.IndexOf("public void ShowA350FapDialog()", StringComparison.Ordinal);
        Assert.True(start >= 0);
        end = dialogs.IndexOf("a350FapForm.ShowForm();", start, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(dialogs[start..end], "RefusesStalePress"));
        start = dialogs.IndexOf("public void ShowA350EfbDialog(bool firstOfficer)", StringComparison.Ordinal);
        end = dialogs.IndexOf("private void ShowSimTabletDialog()", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(dialogs[start..end], "RefusesStalePress"));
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
