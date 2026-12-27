using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Live 2026-12-27, VERT REV/STEP ALT with a temporary plan: about once a minute the title was read torn ("NAV ACCUR
/// DOWNGRADED", or garbage), and each one read as a new page: the title said twice and the pilot put back on the first row, where an
/// Enter meant for TMPY F-PLN pressed another line.</summary>
public class A350MfdTornTitleTests
{
    private const string StepAlts = "v2_mfd_vert_rev_step_alts_tmpy";
    private const string Name = "ACTIVE/F-PLN/VERT REV/ALT";

    private static A350DrawCapture Page(string fixture, string? title = null)
    {
        var cap = A350MfdFixtures.Own(fixture);
        return title == null ? cap : cap with { Texts = cap.Texts.Select(t => t.Text == Name ? t with { Text = title } : t).ToList() };
    }

    private static IReadOnlyList<MfdLine> Lines(A350DrawCapture cap, IReadOnlyList<MfdLine>? before = null) =>
        A350MfdWindow.PageLines(cap, false, before).Lines;

    [Theory]
    [InlineData("NAV ACCUR DOWNGRADED")]
    [InlineData("12000.000000")]
    [InlineData("\u0088r\u0006,$")]
    public void A_torn_title_is_no_new_page_and_neither_is_the_whole_one_after_it(string torn)
    {
        var whole = Lines(Page(StepAlts));
        string title = A350MfdPage.PageTitle(whole)!;
        Assert.StartsWith(Name, title);
        Assert.DoesNotContain(Name, A350MfdPage.PageTitle(Lines(Page(StepAlts, torn)))!);   // read alone, it is torn
        var read = Lines(Page(StepAlts, torn), whole);
        Assert.Equal(title, A350MfdPage.PageTitle(read));
        Assert.Null(A350MfdPage.PageJustChanged(whole, read));
        Assert.Null(A350MfdPage.PageJustChanged(read, Lines(Page(StepAlts), read)));
    }

    // Every other saved page after this one, its own title torn: never read as this page's.
    [Fact]
    public void A_torn_title_never_swallows_a_page_change()
    {
        var page = Lines(Page(StepAlts));
        int seen = 0;
        foreach (var fixture in A350MfdFixtures.All().Where(f => f != StepAlts && f != "v2_mfd_dark"))
        {
            var other = Lines(Page(fixture));
            if (A350MfdPage.PageTitle(other) is not { } title || title.StartsWith(Name, StringComparison.Ordinal)) continue;
            seen++;
            var tornOther = other.Select(l => l.Kind == "title" ? l with { Spoken = A350MfdPage.Unreadable } : l).ToList();
            Assert.Equal(A350MfdPage.Unreadable, A350MfdPage.PageTitle(A350MfdPage.KeepTitle(page, tornOther)));
            Assert.Equal(title, A350MfdPage.PageJustChanged(page, A350MfdPage.KeepTitle(page, other)));
        }
        Assert.True(seen >= 40, $"{seen} pages");
    }

    [Fact]
    public void A_title_that_stays_is_taken()
    {
        var page = Lines(Page(StepAlts));
        var renamed = Page(StepAlts, "NAV ACCUR DOWNGRADED");
        for (int i = 0; i < A350MfdPage.MaxTitleCarried; i++) page = Lines(renamed, page);
        Assert.StartsWith(Name, A350MfdPage.PageTitle(page));
        Assert.StartsWith("NAV ACCUR DOWNGRADED", A350MfdPage.PageJustChanged(page, Lines(renamed, page)));
    }

    [Fact]
    public void An_entry_that_makes_the_plan_temporary_keeps_the_pilots_row()
    {
        static MfdLine[] T(string s) => new[] { new MfdLine("title", s, 0, 0) };
        Assert.True(A350MfdPage.SamePageName(T(Name), T(Name + "; TMPY, yellow")));
        Assert.False(A350MfdPage.SamePageName(T("ACTIVE/INIT"), T("ACTIVE/F-PLN")));
        Assert.False(A350MfdPage.SamePageName(Array.Empty<MfdLine>(), T("ACTIVE/F-PLN")));
    }
}
