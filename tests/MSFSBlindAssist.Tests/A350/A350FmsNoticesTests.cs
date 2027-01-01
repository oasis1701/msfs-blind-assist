using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The notice on an FMS page's top line (<see cref="A350FmsNotices"/>), as the MFD read in flight on 2026-12-23.</summary>
public class A350FmsNoticesTests
{
    private static IReadOnlyList<MfdLine> Page(string system, string? notice)
    {
        var lines = new List<MfdLine> { new("menu", $"{system} menu, cyan", 116, 26) };
        if (notice != null) lines.Add(new MfdLine("text", notice + ", white", 250, 26));
        lines.Add(new MfdLine("text", "Flight number: UAE8MK, white", 613, 29));
        lines.Add(new MfdLine("title", "ACTIVE/F-PLN", 300, 90));
        return lines;
    }

    [Fact]
    public void A_notice_is_said_once_two_reads_agree_and_never_on_the_first_page()
    {
        var n = new A350FmsNotices();
        Assert.Null(n.Observe(Page("FMS 1", "D-ATIS RECEIVED")));
        Assert.Null(n.Observe(Page("FMS 1", "D-ATIS RECEIVED")));   // there before MSFSBA looked
        Assert.Null(n.Observe(Page("FMS 1", null)));
        Assert.Null(n.Observe(Page("FMS 1", null)));
        Assert.Null(n.Observe(Page("FMS 1", "CPNY F-PLN RECEIVED")));
        Assert.Equal("CPNY F-PLN RECEIVED", n.Observe(Page("FMS 1", "CPNY F-PLN RECEIVED")));
        Assert.Null(n.Observe(Page("FMS 1", "CPNY F-PLN RECEIVED")));
    }

    // Heard twice at Dubai on 2026-12-24: the page's top line and the scratchpad both brought D-ATIS RECEIVED.
    [Fact]
    public void A_notice_the_scratchpad_shows_too_is_left_to_the_message_call_out()
    {
        IReadOnlyList<MfdLine> Both(string pad) => Page("FMS 1", "D-ATIS RECEIVED").Append(new MfdLine("scratchpad", pad, 400, 980)).ToList();
        var n = new A350FmsNotices();
        n.Observe(Page("FMS 1", null));
        n.Observe(Page("FMS 1", null));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(Both("Scratchpad: D-ATIS RECEIVED, white")));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(Page("FMS 1", "D-ATIS RECEIVED")));   // the message cleared: already said
        n.Reset();
        n.Observe(Page("FMS 1", null));
        n.Observe(Page("FMS 1", null));
        n.Observe(Both("Scratchpad: ALIGN IRS, amber"));
        Assert.Equal("D-ATIS RECEIVED", n.Observe(Both("Scratchpad: ALIGN IRS, amber")));
    }

    [Fact]
    public void Another_systems_page_decides_nothing()
    {
        var n = new A350FmsNotices();
        n.Observe(Page("FMS 1", null));
        n.Observe(Page("FMS 1", null));
        n.Observe(Page("FMS 1", "D-ATIS RECEIVED"));
        Assert.Equal("D-ATIS RECEIVED", n.Observe(Page("FMS 1", "D-ATIS RECEIVED")));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(Page("ATC COM", "CHECK FMS MESSAGE")));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(Page("ATC COM", null)));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(Page("FMS 1", "D-ATIS RECEIVED")));
    }

    // The system selector open on ATC COM lists "FMS 1 button" over the flight number: ATC COM's page was taken for the FMS's, and its CHECK
    // FMS MESSAGE said as a notice in the place of the one agreed on.
    [Fact]
    public void The_selector_open_on_another_system_decides_nothing()
    {
        var open = A350MfdFixtures.Lines("v2_mfd_selector_open");
        Assert.Contains(open, l => l.Spoken == "FMS 1 button");
        Assert.Null(A350FmsNotices.Notice(open));
        var n = new A350FmsNotices();
        n.Observe(Page("FMS 1", null));
        n.Observe(Page("FMS 1", null));
        for (int i = 0; i < 3; i++) Assert.Null(n.Observe(open));
        // Open on the FMS's own page, its line still says so.
        var fms = open.Select(l => l.Kind == "menu" ? l with { Spoken = "FMS 1 menu, cyan, menu open" } : l).ToList();
        Assert.Equal("CHECK FMS MESSAGE", A350FmsNotices.Notice(fms));
    }

    // A live capture: the notice's place on the page is the reader's, not this test's.
    [Fact]
    public void An_fms_page_with_no_notice_reads_none() =>
        Assert.Equal("", A350FmsNotices.Notice(A350MfdFixtures.Lines("v2_mfd_active_init")));
}
