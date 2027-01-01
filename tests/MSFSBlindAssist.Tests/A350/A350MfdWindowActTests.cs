using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 03 Task 4: whether Enter on an MFD window row clicks the MFD (<see cref="A350MfdWindow.Acts"/>). A line with no click
/// point (the not-readable line) is read and never clicked; a dimmed key does nothing, as before.</summary>
public class A350MfdWindowActTests
{
    [Fact]
    public void A_line_with_no_click_point_does_not_act()
    {
        Assert.False(A350MfdWindow.Acts(new MfdLine("text", "This page is not readable yet", -1, -1)));
        Assert.False(A350MfdWindow.Acts(new MfdLine("button", "INIT button", -1, 300)));
        Assert.False(A350MfdWindow.Acts(new MfdLine("button", "INIT button", 300, -1)));
    }

    [Fact]
    public void A_text_line_with_a_point_acts() => Assert.True(A350MfdWindow.Acts(new MfdLine("text", "NAV DATABASE, white", 0, 0)));

    [Fact]
    public void A_dimmed_key_does_not_act() => Assert.False(A350MfdWindow.Acts(new MfdLine("button", "RETURN button, grey", 400, 900)));

    // What Enter says when it does nothing: the ND window's words on a line with nothing to press, "Unavailable" on a dimmed key,
    // and nothing when it acts (the press says how it went).
    [Fact]
    public void A_line_with_no_click_point_says_there_is_nothing_to_press()
    {
        Assert.Equal("Nothing to press on this line", A350MfdWindow.Refusal(new MfdLine("text", "This page is not readable yet", -1, -1)));
        Assert.Equal("Nothing to press on this line", A350MfdWindow.Refusal(new MfdLine("button", "RETURN button, grey", -1, 300)));
    }

    [Fact]
    public void A_dimmed_key_says_unavailable() =>
        Assert.Equal("Unavailable", A350MfdWindow.Refusal(new MfdLine("button", "RETURN button, grey", 400, 900)));

    [Fact]
    public void A_line_that_acts_has_no_refusal() => Assert.Null(A350MfdWindow.Refusal(new MfdLine("text", "NAV DATABASE, white", 0, 0)));

    // The owner, 2026-11-21 ("Yes, refuse"): a click on an entry field with nothing to type only puts the field in edit mode, and a
    // text box in focus switches the side's MFD mouse off [A350-18]: the next press would be dropped and the next typed entry would
    // land in that field. So Enter on an entry field with the box empty clicks nothing and says so.
    [Theory]
    [InlineData("field")]
    [InlineData("scratchpad")]
    public void An_entry_field_with_nothing_typed_is_refused(string kind) =>
        Assert.Equal("Type the entry first", A350MfdWindow.EmptyEntryRefusal(new MfdLine(kind, "CRZ FL: empty", 300, 400), ""));

    [Theory]
    [InlineData("field")]
    [InlineData("scratchpad")]
    public void An_entry_field_with_a_text_typed_is_not_refused(string kind) =>
        Assert.Null(A350MfdWindow.EmptyEntryRefusal(new MfdLine(kind, "CRZ FL: empty", 300, 400), "350"));

    // Only the plain text boxes: a list opener, a key, a tab, a check box, a selector's option and an F-PLN row are pressed as before.
    [Theory]
    [InlineData("dropdown")]
    [InlineData("button")]
    [InlineData("tab")]
    [InlineData("checkbox")]
    [InlineData("option")]
    [InlineData("menuitem")]
    [InlineData("menu")]
    [InlineData("waypoint")]
    [InlineData("map")]
    [InlineData("text")]
    public void Anything_else_is_pressed_with_nothing_typed(string kind) =>
        Assert.Null(A350MfdWindow.EmptyEntryRefusal(new MfdLine(kind, "RWY: 12L", 300, 400), ""));
}
