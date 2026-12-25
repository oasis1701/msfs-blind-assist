using System.Text.Json;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The EFB shell's gate: a window withholds a page nobody can see (the OIS whose screen is off) and shows one line and at
/// most one button instead. Tested through the shell's pure helpers (a live form built after an await hangs the test host);
/// the page script's half (a gate that opens reads the page again) is pinned in tools/flypad-shell-test.
/// </summary>
public class EfbGateTests
{
    private static EfbGate WithButton(Action? press = null) => new("Screen off", "Turn the screen on", press ?? (() => { }));

    [Fact]
    public void A_closed_gate_shows_its_line_and_no_page_element()
    {
        var elements = FbwEfbForm.GateElements(WithButton());
        Assert.Equal(2, elements.Count);
        Assert.Equal("Screen off", elements[0].Text);
        Assert.Equal("status", elements[0].ControlType);   // a read-only box in the list view, a line in the browser view
        Assert.False(elements[0].Clickable);
        Assert.Equal("Turn the screen on", elements[1].Text);
        Assert.True(elements[1].Clickable);
        Assert.Equal(FbwEfbForm.GateButtonIdx, elements[1].AgentIdx);

        Assert.Single(FbwEfbForm.GateElements(new EfbGate("Screen off")));   // no button text: the line alone

        using var doc = JsonDocument.Parse(FbwEfbForm.RenderJson("", elements, false, gated: true));
        Assert.True(doc.RootElement.GetProperty("gate").GetBoolean());
        Assert.Equal(2, doc.RootElement.GetProperty("items").GetArrayLength());

        // Nothing of the page is pressed while it is withheld: any index but the gate's own button is ignored.
        Assert.Equal(FbwEfbForm.GatePress.Ignore, FbwEfbForm.GatePressFor(WithButton(), 5));
        Assert.Equal(FbwEfbForm.GatePress.Ignore, FbwEfbForm.GatePressFor(new EfbGate("Screen off"), FbwEfbForm.GateButtonIdx));
    }

    [Fact]
    public void The_gates_button_runs_its_action()
    {
        int ran = 0;
        var gate = WithButton(() => ran++);
        Assert.Equal(FbwEfbForm.GatePress.RunButton, FbwEfbForm.GatePressFor(gate, FbwEfbForm.GateButtonIdx));
        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Equal(1, ran);

        // A Press that throws must not take the window down.
        Assert.False(FbwEfbForm.RunGateButton(WithButton(() => throw new InvalidOperationException("boom"))));
    }

    [Fact]
    public void An_open_gate_changes_nothing()
    {
        Assert.Equal(FbwEfbForm.GatePress.NotGated, FbwEfbForm.GatePressFor(null, 5));
        Assert.Equal(FbwEfbForm.GatePress.NotGated, FbwEfbForm.GatePressFor(null, FbwEfbForm.GateButtonIdx));
        Assert.Null(FbwEfbForm.ReadGate(null));
        Assert.Null(FbwEfbForm.ReadGate(() => null));
        Assert.Null(FbwEfbForm.ReadGate(() => throw new InvalidOperationException("boom")));   // a throwing gate is no gate
        Assert.Equal("Screen off", FbwEfbForm.ReadGate(() => new EfbGate("Screen off"))!.Said);

        // The page's payload is byte-identical to what it was before the gate existed.
        var page = new List<FbwEfbForm.EFBElement> { new() { Index = 0, AgentIdx = 3, Text = "Hello", Kind = "text" } };
        string before = FbwEfbForm.RenderJson("OFP", page, false);
        Assert.Equal(before, FbwEfbForm.RenderJson("OFP", page, false, gated: false));
        Assert.DoesNotContain("\"gate\"", before);

        // The list view's page announcement is the one it always made: the page once, again only when it changes.
        Assert.Equal("OFP", FbwEfbForm.NextListPageAnnouncement(false, "OFP", "", out string previous));
        Assert.Equal("OFP", previous);
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous));
        Assert.Equal("MENU", FbwEfbForm.NextListPageAnnouncement(false, "MENU", previous, out previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "", previous, out previous));
    }

    [Fact]
    public void A_gate_that_opens_reads_the_page_again_once()
    {
        // List view: the page was announced, the gate closed (nothing said, the memory cleared), the gate opened: said once.
        Assert.Equal("OFP", FbwEfbForm.NextListPageAnnouncement(false, "OFP", "", out string previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(true, "OFP", previous, out previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(true, "OFP", previous, out previous));
        Assert.Equal("OFP", FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous));

        // A page change that arrives while the gate is closed is not said; the page as it is when the gate opens is.
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(true, "MENU", previous, out previous));
        Assert.Equal("MENU", FbwEfbForm.NextListPageAnnouncement(false, "MENU", previous, out previous));
    }

    [Fact]
    public void A_gate_line_is_not_repeated_while_it_stays()
    {
        var speech = new FbwEfbForm.GateSpeech();
        var off = new EfbGate("Screen off");
        Assert.Equal("Screen off", speech.Next(off));            // spoken once when the gate closes
        Assert.Null(speech.Next(off));                           // not again while it stays closed
        Assert.Null(speech.Next(new EfbGate("Screen off", "Turn the screen on", () => { })));   // a button appearing is no new line
        Assert.Equal("No power", speech.Next(new EfbGate("No power")));   // another line is new, spoken once
        Assert.Null(speech.Next(new EfbGate("No power")));
        Assert.Null(speech.Next(null));                          // opening says nothing: the page is read by the shell
        Assert.Equal("Screen off", speech.Next(off));            // closing again is a new closing
    }

    // Final review 3, I1: a window the pilot closed says nothing. Its status timer keeps asking the gate while it is hidden; the line is
    // spoken only while the window is shown, and hiding it forgets the line said, so opening it again says the gate's line as it is then,
    // once.
    [Fact]
    public void A_closed_window_says_no_gate_line_and_says_the_current_one_once_when_opened_again()
    {
        var speech = new FbwEfbForm.GateSpeech();
        var off = new EfbGate("Screen off");
        var starting = new EfbGate("Screen starting: its safety test takes up to 30 seconds");

        Assert.Equal("Screen off", speech.Next(off, visible: true));   // opened onto a closed gate: said once
        speech.Hidden();                                               // the pilot closes the window
        Assert.Null(speech.Next(starting, visible: false));             // the gate changes while hidden: nothing said
        Assert.Null(speech.Next(off, visible: false));
        Assert.Null(speech.Next(null, visible: false));                 // opens and closes again while hidden: nothing
        Assert.Null(speech.Next(starting, visible: false));

        Assert.Equal(starting.Said, speech.Next(starting, visible: true));   // opened again: the current line, once
        Assert.Null(speech.Next(starting, visible: true));

        // Closed onto the line already said, and opened again with the gate unchanged: said again, once (the window was gone meanwhile).
        speech.Hidden();
        Assert.Equal(starting.Said, speech.Next(starting, visible: true));
        Assert.Null(speech.Next(starting, visible: true));
    }

    [Fact]
    public void Both_sides_windows_opened_once_and_closed_say_nothing_twice()
    {
        var captain = new FbwEfbForm.GateSpeech();
        var firstOfficer = new FbwEfbForm.GateSpeech();
        var off = new EfbGate("Screen off");
        Assert.Equal("Screen off", captain.Next(off, visible: true));
        captain.Hidden();
        Assert.Equal("Screen off", firstOfficer.Next(off, visible: true));
        firstOfficer.Hidden();

        // Shutdown, power-up, DISPLAY CYCLE with both windows closed: neither says a word.
        foreach (var g in new[] { new EfbGate("Screen starting: its safety test takes up to 30 seconds"), null,
                     new EfbGate("Not shown: its screen shows the flight displays"), off })
        {
            Assert.Null(captain.Next(g, visible: false));
            Assert.Null(firstOfficer.Next(g, visible: false));
        }
    }

    [Fact]
    public void A_closed_list_view_announces_no_page_and_says_it_once_when_shown()
    {
        // The page was announced, the gate closed, the gate opens while the window is hidden: nothing said then...
        Assert.Equal("OFP", FbwEfbForm.NextListPageAnnouncement(false, "OFP", "", out string previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(true, "OFP", previous, out previous));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous, visible: false));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous, visible: false));
        // ...and the page once when the window is shown again.
        Assert.Equal("OFP", FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous, visible: true));
        Assert.Null(FbwEfbForm.NextListPageAnnouncement(false, "OFP", previous, out previous, visible: true));
    }

    [Fact]
    public void Showing_the_window_applies_again_only_a_closed_gate()
    {
        // Opened: a closed gate is applied at once (its line said once); an open gate, and every window with no gate, as before.
        Assert.True(FbwEfbForm.ApplyOnShow(visible: true, gated: true));
        Assert.False(FbwEfbForm.ApplyOnShow(visible: true, gated: false));
        Assert.False(FbwEfbForm.ApplyOnShow(visible: false, gated: true));
    }
}
