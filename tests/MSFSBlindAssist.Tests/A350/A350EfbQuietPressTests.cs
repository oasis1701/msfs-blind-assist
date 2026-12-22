using System.Text.Json;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The owner, owner check 69 (2026-12-20): "Drop it on switches". On the A350's tablet a switch says only its read-back after a
/// press ("Cabin Lights Persistence, off"); the window's echo at the press ("Activating Cabin Lights Persistence, on") goes, and a
/// plain key, which has no read-back, keeps it. The reader marks its switches (<c>quietPress</c>); this is the app's side, the mark's
/// way from the scrape to the window's page. The reader's side is run in tools/a350-ois-test (efb-quietpress.test.js), the page's
/// in tools/flypad-shell-test (A_switch_with_a_quiet_press_says_only_its_read_back and its neighbors). The last test is a source
/// scan and says so in its name.
/// </summary>
public class A350EfbQuietPressTests
{
    private static List<CoherentPmdgEfbClient.ScrapeElement> Scrape(string json) =>
        JsonSerializer.Deserialize<List<CoherentPmdgEfbClient.ScrapeElement>>(json)!;

    private const string Settings = "[" +
        "{\"kind\":\"button\",\"text\":\"Cabin Lights Persistence, on\",\"clickable\":true,\"key\":\"switch:Cabin Lights Persistence\",\"announceChange\":true,\"quietPress\":true,\"idx\":7}," +
        "{\"kind\":\"button\",\"text\":\"Reset Settings\",\"clickable\":true,\"key\":\"button:Reset Settings\",\"idx\":8}]";

    [Fact]
    public void The_mark_travels_from_the_scrape_to_the_windows_page()
    {
        var scraped = Scrape(Settings);
        Assert.True(scraped[0].quietPress);
        Assert.False(scraped[1].quietPress);

        var push = CoherentPmdgEfbClient.FlattenElements("Settings", scraped);
        Assert.Equal("true", push["items.0.quietPress"]);
        Assert.DoesNotContain("items.1.quietPress", push.Keys);

        var parsed = FbwEfbForm.ParseElements(push);
        Assert.True(parsed[0].QuietPress);
        Assert.False(parsed[1].QuietPress);

        using var doc = JsonDocument.Parse(FbwEfbForm.RenderJson("Settings", parsed, true));
        var items = doc.RootElement.GetProperty("items");
        Assert.True(items[0].GetProperty("quietPress").GetBoolean());
        Assert.False(items[1].GetProperty("quietPress").GetBoolean());
    }

    // Every other reader's push and signature are what they were, byte for byte: the mark is there only where a reader set it.
    [Fact]
    public void A_reader_that_does_not_set_it_pushes_no_such_key_and_keeps_its_signature()
    {
        var plain = new CoherentPmdgEfbClient.ScrapeElement { idx = 3, kind = "button", text = "Passenger 1L: Open", clickable = true, announceChange = true };
        var push = CoherentPmdgEfbClient.FlattenElements("Doors", new[] { plain });
        Assert.DoesNotContain(push.Keys, k => k.EndsWith(".quietPress"));
        Assert.False(FbwEfbForm.ParseElements(push)[0].QuietPress);
        Assert.EndsWith("///0//|", CoherentPmdgEfbClient.ElementsSignature("Doors", new[] { plain }));
    }

    // The window is drawn again only when the signature changes: a switch that turns quiet, or stops, must change it.
    [Fact]
    public void The_mark_changes_the_signature()
    {
        var loud = new CoherentPmdgEfbClient.ScrapeElement { idx = 7, kind = "button", text = "Cabin Lights Persistence, on", clickable = true, announceChange = true };
        var quiet = new CoherentPmdgEfbClient.ScrapeElement { idx = 7, kind = "button", text = "Cabin Lights Persistence, on", clickable = true, announceChange = true, quietPress = true };
        Assert.NotEqual(CoherentPmdgEfbClient.ElementsSignature("Settings", new[] { loud }), CoherentPmdgEfbClient.ElementsSignature("Settings", new[] { quiet }));
    }

    // A SOURCE SCAN, not a run: the page's script is run in tools/flypad-shell-test. Here only that its text in FbwEfbForm.cs still
    // holds the rule, so a build that lost it fails in this suite too: a dimmed control says "Unavailable" before the mark is
    // looked at, and the echo is skipped for a marked control alone.
    [Fact]
    public void The_windows_page_source_skips_the_press_echo_for_a_marked_switch_alone()
    {
        string page = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Forms", "FBWA380", "FbwEfbForm.cs"));
        int dimmed = page.IndexOf("if (this.getAttribute('data-disabled') === 'true') { announce('Unavailable'); return; }", StringComparison.Ordinal);
        int echo = page.IndexOf("if (this.getAttribute('data-quiet-press') !== 'true')", StringComparison.Ordinal);
        Assert.True(dimmed >= 0 && echo > dimmed, "the dimmed check comes first, then the echo behind the mark");
        Assert.Contains("announce('Activating ' + (this.getAttribute('data-press') || this.textContent || ''));", page);
    }
}
