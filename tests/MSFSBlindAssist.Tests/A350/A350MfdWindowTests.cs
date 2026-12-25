using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-03 Task 5: the MFD window on a 2.0.0 MFD shown away from its home unit (the captain's OIS ON CENTER moves the
/// captain's MFD to the outer left unit): its first line says where, as the status display says it, and has nothing
/// to press; the page's lines follow unchanged.</summary>
public class A350MfdWindowTests
{
    [Fact]
    public void The_window_says_where_a_moved_mfd_is_in_its_first_line()
    {
        var own = A350MfdFixtures.Own("v2_mfd_active_fpln");
        var home = A350MfdWindow.PageLines(own, false);
        var moved = A350MfdWindow.PageLines(own, false, where: "On the outer left screen.");

        Assert.Equal("On the outer left screen.", moved.Shown[0]);
        Assert.Equal(home.Shown, moved.Shown.Skip(1));
        Assert.Equal(home.Listed, moved.Listed.Skip(1));
        Assert.Equal(home.Lines, moved.Lines.Skip(1));
        Assert.False(A350MfdWindow.Acts(moved.Listed[0]));
        Assert.Equal("Nothing to press on this line", A350MfdWindow.Refusal(moved.Listed[0]));
        // The page's title and its own first line are found as before, one row on.
        for (int i = 0; i < home.Lines.Count; i++)
            Assert.Equal(A350MfdWindow.ListedIndex(home.Lines, i) + 1, A350MfdWindow.ListedIndex(moved.Lines, i + 1));
    }

    // A moved MFD that went dark says dark, as the status display does; its line of where is no more.
    [Fact]
    public void A_dark_mfd_says_dark_alone()
    {
        var dark = A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_active_fpln"), true, where: "On the outer left screen.");
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, dark.Shown);
        Assert.Empty(dark.Listed);
    }

    // The line of where, carried in the window's last lines, is never taken for a page line on the next read.
    [Fact]
    public void The_next_read_keeps_one_line_of_where()
    {
        var own = A350MfdFixtures.Own("v2_mfd_active_fpln");
        var first = A350MfdWindow.PageLines(own, false, where: "On the outer left screen.");
        var next = A350MfdWindow.PageLines(own, false, first.Lines, where: "On the outer left screen.");
        Assert.Equal(first.Shown, next.Shown);
        Assert.Single(next.Lines, l => l.Spoken == "On the outer left screen.");
    }
}
