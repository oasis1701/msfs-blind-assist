using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The fix wave of 2026-12-20 on the tablet window, the app's side of it (the reader's side is tools/a350-ois-test, the page's
/// tools/flypad-shell-test). Three fields only the A350 tablet's reader sets travel from its scrape to the window's page:
/// <c>sensitive</c> (an account box read in plain while the tablet's Streamer Mode is off, [A350-12]), <c>pressText</c> (a control's
/// line without its hover text, said around the pilot's own press) and <c>valueNote</c> (a failure's "armed" or "active", said after
/// its mode). And the proof that an account value reaches the box on screen and nothing the app says or logs. Values are made up.
/// The last three tests are source scans and say so in their names: they read the handler's, the log calls' and the page's text
/// where no window can be built in a test; the behavior they stand beside is run in the tests named in their comments.
/// </summary>
public class A350EfbAccountBoxTests
{
    private const string Value = "TESTVALUE12345";

    private static string Source(params string[] path) =>
        File.ReadAllText(Path.Combine(new[] { ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist" }.Concat(path).ToArray()));

    private static string Between(string source, string from, string to)
    {
        int a = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, "not found: " + from);
        int b = source.IndexOf(to, a + from.Length, StringComparison.Ordinal);
        Assert.True(b > a, "not found after it: " + to);
        return source[a..b];
    }

    // The scrape as the tablet's reader gives it, read by the client exactly as the poll reads it.
    private static List<CoherentPmdgEfbClient.ScrapeElement> Scrape(string json) =>
        JsonSerializer.Deserialize<List<CoherentPmdgEfbClient.ScrapeElement>>(json)!;

    private static readonly string ThirdParty = "[" +
        "{\"kind\":\"button\",\"text\":\"Streamer Mode, off\",\"clickable\":true,\"key\":\"switch:Streamer Mode\",\"announceChange\":true,\"idx\":14}," +
        "{\"kind\":\"\",\"controlType\":\"text\",\"text\":\"SimBrief User ID\",\"key\":\"field:SimBrief User ID\",\"commit\":\"enter\",\"value\":\"" + Value + "\",\"sensitive\":true,\"idx\":15}," +
        "{\"kind\":\"\",\"controlType\":\"text\",\"text\":\"Hoppie Callsign, 14 characters\",\"key\":\"field:Hoppie Callsign\",\"commit\":\"enter\",\"secret\":true,\"idx\":16}," +
        "{\"kind\":\"button\",\"text\":\"Cabin Lights Persistence, on. Keeps the cabin light levels.\",\"pressText\":\"Cabin Lights Persistence, on\",\"clickable\":true,\"key\":\"switch:Cabin Lights Persistence\",\"announceChange\":true,\"idx\":17}," +
        "{\"kind\":\"\",\"controlType\":\"select\",\"text\":\"GEN 1A FAULT\",\"value\":\"Dynamic\",\"valueNote\":\"armed\",\"options\":[\"Disabled\",\"Instant\",\"Dynamic\"],\"clickable\":true,\"key\":\"dropdown:GEN 1A FAULT\",\"idx\":18}]";

    [Fact]
    public void The_three_fields_travel_from_the_scrape_to_the_windows_page()
    {
        var scraped = Scrape(ThirdParty);
        Assert.True(scraped[1].sensitive);
        Assert.Equal("Cabin Lights Persistence, on", scraped[3].pressText);
        Assert.Equal("armed", scraped[4].valueNote);

        var push = CoherentPmdgEfbClient.FlattenElements("Settings", scraped);
        Assert.Equal("true", push["items.1.sensitive"]);
        Assert.Equal("Cabin Lights Persistence, on", push["items.3.pressText"]);
        Assert.Equal("armed", push["items.4.valueNote"]);

        var parsed = FbwEfbForm.ParseElements(push);
        Assert.True(parsed[1].Sensitive);
        Assert.False(parsed[1].Secret);
        Assert.True(parsed[2].Secret);
        Assert.False(parsed[2].Sensitive);
        Assert.Equal("Cabin Lights Persistence, on", parsed[3].PressText);
        Assert.Equal("armed", parsed[4].ValueNote);

        using var doc = JsonDocument.Parse(FbwEfbForm.RenderJson("Settings", parsed, true));
        var items = doc.RootElement.GetProperty("items");
        Assert.True(items[1].GetProperty("sensitive").GetBoolean());
        Assert.Equal(Value, items[1].GetProperty("value").GetString());
        Assert.False(items[2].GetProperty("sensitive").GetBoolean());
        Assert.True(items[2].GetProperty("secret").GetBoolean());
        Assert.Equal("Cabin Lights Persistence, on", items[3].GetProperty("pressText").GetString());
        Assert.Equal("armed", items[4].GetProperty("valueNote").GetString());
        Assert.Equal("Dynamic", items[4].GetProperty("value").GetString());   // the mark is no part of the value
    }

    // Every other reader's push is what it was, byte for byte: the keys exist only where the tablet's reader set the field.
    [Fact]
    public void A_reader_that_sets_none_of_them_pushes_no_such_key()
    {
        var plain = new CoherentPmdgEfbClient.ScrapeElement { idx = 3, kind = "button", text = "Passenger 1L: Open", clickable = true, announceChange = true };
        var push = CoherentPmdgEfbClient.FlattenElements("Doors", new[] { plain });
        Assert.DoesNotContain(push.Keys, k => k.EndsWith(".sensitive") || k.EndsWith(".pressText") || k.EndsWith(".valueNote"));
        var parsed = FbwEfbForm.ParseElements(push)[0];
        Assert.False(parsed.Sensitive);
        Assert.Equal("", parsed.PressText);
        Assert.Equal("", parsed.ValueNote);
        Assert.False(FbwEfbForm.ValueFree(parsed));
    }

    // [A350-12]: the account value is in the push and the page's data once, as the box's own value, and nowhere else.
    [Fact]
    public void An_account_value_is_in_its_own_boxs_value_and_nowhere_else()
    {
        var push = CoherentPmdgEfbClient.FlattenElements("Settings", Scrape(ThirdParty));
        Assert.Equal(new[] { "items.1.value" }, push.Where(kv => kv.Value.Contains(Value)).Select(kv => kv.Key).ToArray());
        Assert.DoesNotContain(push.Keys, k => k.Contains(Value));

        var parsed = FbwEfbForm.ParseElements(push);
        string render = FbwEfbForm.RenderJson("Settings", parsed, true);
        Assert.Single(Regex.Matches(render, Regex.Escape(Value)));
        using var doc = JsonDocument.Parse(render);
        Assert.Equal(Value, doc.RootElement.GetProperty("items")[1].GetProperty("value").GetString());
    }

    // What the window can say of a page: an alert's text, and nothing of any other element. A box is no alert, whatever it holds.
    [Fact]
    public void Nothing_of_an_account_box_is_spoken_from_a_push()
    {
        var parsed = FbwEfbForm.ParseElements(CoherentPmdgEfbClient.FlattenElements("Settings", Scrape(ThirdParty)));
        var fresh = FbwEfbForm.TakeNewAlerts(parsed.Select(e => (e.Kind, (string?)e.Key, e.Text)), new HashSet<string>());
        Assert.Empty(fresh);
    }

    // Everything the window says after the pilot's Enter in an account box, read in plain or protected, with what the speech log
    // would keep of it (every announcement goes through A350SpeechLog.ForTheLog): no value in any of it.
    [Fact]
    public void Nothing_the_window_says_about_a_typed_account_value_holds_it()
    {
        var parsed = FbwEfbForm.ParseElements(CoherentPmdgEfbClient.FlattenElements("Settings", Scrape(ThirdParty)));
        foreach (var box in new[] { parsed[1], parsed[2] })
        {
            Assert.True(FbwEfbForm.ValueFree(box));
            var said = new List<string>
            {
                FbwEfbForm.FieldSetSpoken(box.Text, Value, FbwEfbForm.ValueFree(box)),
                FbwEfbForm.SecretNotChanged(box.Text),
                FbwEfbForm.SetRefusal(true, new List<FbwEfbForm.EFBElement>(), box.AgentIdx, box.Text)!,
            };
            foreach (string line in said)
            {
                Assert.DoesNotContain(Value, line);
                Assert.DoesNotContain(Value, A350SpeechLog.ForTheLog(line));
            }
            // The set itself carries the flag to the reader, whose notices then name the box only ("<label> was not taken").
            var payload = FbwEfbForm.SetPayload(box.AgentIdx.ToString(), Value, "text", FbwEfbForm.ValueFree(box));
            Assert.Equal("true", payload["secret"]);
            Assert.EndsWith(",true)", CoherentPmdgEfbClient.ForA350Efb(false).BuildCommandExpression("set_element_value", payload));
        }
        Assert.Equal("SimBrief User ID not changed", FbwEfbForm.SecretNotChanged(parsed[1].Text));
        Assert.Equal("Hoppie Callsign not changed", FbwEfbForm.SecretNotChanged(parsed[2].Text));
    }

    // A SOURCE SCAN, not a run: the list view (the window's fallback when its browser view fails) glues the pieces tested above
    // (ValueFree, SetGoes, SetRefusal, SetPayload, FieldSetSpoken) together in one key handler, and a window cannot be built in a
    // test, as for the neighbors. It checks the handler's text only: the password characters follow Secret alone (an account box
    // read in plain shows its value), the hold is the protected box's, the refusal, the set and the confirmation take ValueFree,
    // and the handler has no other announcement and no log call. What those pieces then say is the test above.
    [Fact]
    public void The_list_view_boxs_source_passes_ValueFree_to_its_refusal_its_set_and_its_confirmation()
    {
        string box = Between(Source("Forms", "FBWA380", "FbwEfbForm.cs"), "if (el.ControlType is \"text\" or \"select\" or \"range\")", "if (el.ControlType == \"status\")");
        Assert.Contains("UseSystemPasswordChar = el.Secret", box);
        Assert.Contains("bool quiet = ValueFree(el);", box);
        Assert.Contains("SetGoes(secret, typedSinceFocus, tb.Text)", box);
        Assert.Contains("SetRefusal(quiet, _elements, r.AgentIdx, fieldName, KeyToSend(r.ItemKey))", box);
        Assert.Contains("SetPayload(r.AgentIdx.ToString(), sent, controlType, quiet, KeyToSend(r.ItemKey),", box);
        Assert.Contains("WaitForAnswer(r, fieldName, controlType, tb.Text, quiet)", box);   // the sim tablet's, said on its answer
        Assert.Contains("_announcer.Announce(FieldSetSpoken(fieldName, tb.Text, quiet));", box);
        // Its four announcements are those, the refusal, "Unavailable" and a slider's "Type a number" (fixed words): no other
        // line of the handler speaks. What is sent is the box's own text, but for a slider's number.
        Assert.Contains("string sent = tb.Text;", box);
        Assert.Contains("_announcer.Announce(\"Type a number\");", box);
        Assert.Equal(3, Regex.Matches(box, @"_announcer\.").Count);
        Assert.Single(Regex.Matches(box, @"AnnounceUnavailable\(\)"));
        Assert.DoesNotContain("Log.", box);
    }

    // A SOURCE SCAN, not a run: it reads the text of every Log call in the client and the window and checks what each fills in.
    // A log line there is a fixed text with, at most, an exception's message, the device's name, the browser's failure kind, or a
    // page's own error (which the tablet's client withholds: A350EfbWindowTests); a later line that fills in anything else, or
    // joins text on, fails here. That no account value reaches a log when a scrape is handled is run in
    // A350EfbWindowTests.An_account_value_in_a_scrape_reaches_the_push_and_no_log.
    [Fact]
    public void The_source_of_every_log_call_in_the_client_and_the_window_fills_in_only_a_listed_expression()
    {
        string[] allowed = { "ex.Message", "_titleNeedle", "error", "args.ProcessFailedKind" };
        int calls = 0;
        foreach (string file in new[] { Source("SimConnect", "CoherentPmdgEfbClient.cs"), Source("Forms", "FBWA380", "FbwEfbForm.cs") })
            foreach (Match call in Regex.Matches(file, @"Log\.(Debug|Info|Warn|Error)\([^;]*;", RegexOptions.Singleline))
            {
                calls++;
                Assert.DoesNotContain(" + ", call.Value);   // no text joined on: only the holes below carry anything
                foreach (Match hole in Regex.Matches(call.Value, @"\{([^{}]+)\}"))
                    Assert.Contains(hole.Groups[1].Value, allowed);
            }
        Assert.True(calls >= 15, "the scan found the log calls");
        Assert.DoesNotContain("Log.Channel", Source("SimConnect", "CoherentPmdgEfbClient.cs"));
        Assert.DoesNotContain("Log.Channel", Source("Forms", "FBWA380", "FbwEfbForm.cs"));
    }

    // A SOURCE SCAN, not a run: the read-back after a press is the page's own script, run in tools/flypad-shell-test
    // (A_press_says_the_name_and_the_new_state_only_never_the_hover_text and its neighbors). Here only that the script's text in
    // FbwEfbForm.cs still announces saidNow (the reader's press text where it gives one) and no longer the control's whole label,
    // so a build that lost the rule fails in this suite too, which runs on every change to the form.
    [Fact]
    public void The_windows_page_source_announces_saidNow_after_a_press_and_never_the_whole_label()
    {
        string page = Source("Forms", "FBWA380", "FbwEfbForm.cs");
        Assert.Contains("var saidNow = it.pressText ? it.pressText + (it.disabled ? ', dimmed' : '') : label;", page);
        Assert.Contains("saidBefore !== saidNow && it.announceChange === true", page);
        Assert.Contains("announce(saidNow);", page);
        Assert.DoesNotContain("announce(label);", page);
    }
}
