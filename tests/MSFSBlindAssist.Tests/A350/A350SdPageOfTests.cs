using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 26's re-review: the SD was read by the page the A350's variable says (INI_ECAM_ACTIVE_PAGE), which reaches MSFSBA a
/// moment after the draw shows a new page, so a new page could be read by the old page's fields. A draw names its own page: on 2.0.0 by
/// the title the page draws at its top left (every v2 page capture: A350SdPageTests.Every_page_is_named), and the page STATUS shows is
/// found the same way.</summary>
public class A350SdPageOfTests
{
    // A draw that names no page names none: the reader then falls back to the variable.
    [Fact]
    public void An_empty_sd_names_no_page() =>
        Assert.Null(A350SdPage.PageOf(Array.Empty<IReadOnlyList<DrawnCell>>()));

    // Review m3: a stray text where another page's value stands does not hide the page its title names; a page's name drawn anywhere
    // but the title's place names nothing.
    [Fact]
    public void A_stray_text_does_not_hide_the_page_drawn()
    {
        var rows = A350SdPageTests.Rows("fctl_engines");
        IReadOnlyList<IReadOnlyList<DrawnCell>> With(params DrawnCell[] cells) => rows.Append(cells).ToList();
        Assert.Equal(10, A350SdPage.PageOf(With(new DrawnCell("XX", "amber", 182, 333), new DrawnCell("XX", "amber", 602, 395))));
        var untitled = rows.Select(r => (IReadOnlyList<DrawnCell>)r.Where(c => c.Text != "F/CTL").ToList()).ToList();
        Assert.Null(A350SdPage.PageOf(untitled));
        Assert.Null(A350SdPage.PageOf(untitled.Append(new[] { new DrawnCell("ENG", "white", 400, 600) }).ToList()));
    }

    // Review M1: the page STATUS shows is found as any draw's page is, one way for both; STATUS drawn shows no other page.
    [Theory]
    [InlineData("hyd_engines", 2)]
    [InlineData("fctl_apu", 10)]
    [InlineData("status_gen1a", null)]
    [InlineData("status_switched", null)]
    public void Status_shows_the_page_its_draw_names(string fixture, int? page) =>
        Assert.Equal(page, A350SdPage.StatusShowing(A350SdPageTests.Rows(fixture)));
}
