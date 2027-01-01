using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 03 Task 4: the page composes lines from a screen model alone (<see cref="A350MfdPage.Read"/>).</summary>
public class A350MfdScreenReadTests
{
    private static readonly A350Rgba White = new(1, 1, 1, 1), Black = new(0, 0, 0, 1), Grey = new(0.5f, 0.5f, 0.5f, 1);

    /// <summary>A screen holding only the common frame: the title on its grey bar, the flight number, the ACTIVE menu.</summary>
    private static MfdScreen Frame(bool bodyDescribed) => new(0, "", bodyDescribed,
        new[]
        {
            new MfdScreenText("ACTIVE/INIT", 30, 137, Black, MfdScreenText.PageOwn, Grey),
            new MfdScreenText("UAE111", 613, 36, White, MfdScreenText.PageOwn, null),
            new MfdScreenText("ACTIVE", 40, 40, White, 0, null),
        },
        new[]
        {
            new MfdScreenElement("menu", "MainHeaderDropdownMenu", 10, 10, 150, 40, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
        });

    [Fact]
    public void Read_says_so_when_the_body_is_not_described()
    {
        var described = A350MfdPage.Read(Frame(true));
        var undescribed = A350MfdPage.Read(Frame(false));

        Assert.Equal(new[] { "ACTIVE menu, white", "Flight number: UAE111, white", "ACTIVE/INIT" }, described.Select(l => l.Spoken));
        Assert.Equal(described, undescribed.Take(described.Count));
        Assert.Equal(described.Count + 1, undescribed.Count);
        Assert.Equal("text", undescribed[^1].Kind);
        Assert.Equal("This page is not readable yet", undescribed[^1].Spoken);
        Assert.DoesNotContain(described, l => l.Spoken.Contains("not readable", StringComparison.Ordinal));
    }

    // The line is read, never clicked: on a page the reader cannot read, a click could land on any control.
    [Fact]
    public void The_not_readable_line_has_no_click_point()
    {
        var line = A350MfdPage.Read(Frame(false))[^1];
        Assert.Equal("This page is not readable yet", line.Spoken);
        Assert.Equal(-1f, line.ClickX);
        Assert.Equal(-1f, line.ClickY);
    }

    // Side-local positions are never negative on any fixture (an assumption the model does not guarantee), so no line read from a
    // capture is one without a click point.
    [Theory]
    [MemberData(nameof(A350MfdOwnScreenTests.Sides), MemberType = typeof(A350MfdOwnScreenTests))]
    public void No_fixture_line_lacks_a_click_point(string fixture, int side)
    {
        if (A350MfdFixtures.Reading(fixture, side).Shown is not { } shown) return;   // v2_mfd_dark: no MFD drawn
        Assert.All(A350MfdShapes.ReadCapture(shown.Capture), l => Assert.True(l.ClickX >= 0 && l.ClickY >= 0, $"side {side}: {l}"));
    }

    // A revision pop-up with no page frame element after it owns every later element as its own control, but never the bar
    // made up for the open notepad, which no capture element ever was: the notepad's no-box line stays out of the pop-up.
    [Fact]
    public void A_pop_up_with_no_end_element_does_not_own_the_notepad_bar()
    {
        var screen = new MfdScreen(0, "", true,
            new[] { new MfdScreenText("INSERT NEXT WPT", 450, 250, White, 1, null) },
            new[]
            {
                new MfdScreenElement("menu", "UIFlightplanRevisionsMenu", 400, 200, 400, 500, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
                new MfdScreenElement("popup", "NextWaypointPopup", 0, 0, 0, 0, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
                new MfdScreenElement("textbox", "BaseUITextBox", 450, 300, 200, 40, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
                new MfdScreenElement("popup", A350MfdPage.NotepadBar, 20, 950, 769, 59,
                    MfdElementState.Shown | MfdElementState.Enabled | MfdElementState.Open, 0, 0),
            });
        var lines = A350MfdPage.Read(screen);
        Assert.Contains(lines, l => l.Spoken == "INSERT NEXT WPT, white" && l.Popup);
        var noBox = Assert.Single(lines, l => l.Spoken == A350MfdPage.NotepadNoBox);
        Assert.False(noBox.Popup);
    }

    /// <summary>The scratchpad's box with an FMS message in it, and the notepad's bar with the given state.</summary>
    private static MfdScreen ScratchpadWithBar(MfdElementState barState) => new(0, "", true,
        new[] { new MfdScreenText("NAV ACCURACY UPGRADED", 146, 979, Black, MfdScreenText.PageOwn, White) },
        new[]
        {
            new MfdScreenElement("textbox", "NotepadTextbox", 129, 960, 597, 39, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
            new MfdScreenElement("popup", A350MfdPage.NotepadBar, 20, 950, 769, 59, barState, 0, 0),
        });

    // The notepad is open only while its bar says so: a bar kept with Open clear is a closed notepad, and the FMS message stays.
    [Fact]
    public void A_notepad_bar_without_Open_leaves_the_notepad_closed()
    {
        var lines = A350MfdPage.Read(ScratchpadWithBar(MfdElementState.Shown | MfdElementState.Enabled));
        Assert.Equal("Scratchpad: NAV ACCURACY UPGRADED, white", A350MfdPage.Scratchpad(lines));
    }

    [Fact]
    public void A_notepad_bar_with_Open_hides_the_message_as_before()
    {
        var lines = A350MfdPage.Read(ScratchpadWithBar(MfdElementState.Shown | MfdElementState.Enabled | MfdElementState.Open));
        Assert.Equal("Scratchpad: empty", A350MfdPage.Scratchpad(lines));
    }

    /// <summary>The scratchpad's box with a black FMS message in it, drawn on the given box or on none.</summary>
    private static MfdScreen BlackMessage(A350Rgba? background) => new(0, "", true,
        new[] { new MfdScreenText("CHECK IRS/AIRPORT POS", 146, 979, Black, MfdScreenText.PageOwn, background) },
        new[] { new MfdScreenElement("textbox", "NotepadTextbox", 129, 960, 597, 39, MfdElementState.Shown | MfdElementState.Enabled, 0, 0) });

    // A black message with no box under it reads black, which the window takes for no read of the message (a reading caught the box
    // undrawn); on its amber box it reads amber, a real read.
    [Fact]
    public void A_black_message_with_no_box_reads_black_and_is_no_read()
    {
        string? pad = A350MfdPage.Scratchpad(A350MfdPage.Read(BlackMessage(null)));
        Assert.Equal("Scratchpad: CHECK IRS/AIRPORT POS, black", pad);
        Assert.True(A350MfdPage.NoMessageRead(pad!));
    }

    [Fact]
    public void A_black_message_on_its_amber_box_reads_amber()
    {
        string? pad = A350MfdPage.Scratchpad(A350MfdPage.Read(BlackMessage(new A350Rgba(1, 0.6f, 0, 1))));
        Assert.Equal("Scratchpad: CHECK IRS/AIRPORT POS, amber", pad);
        Assert.False(A350MfdPage.NoMessageRead(pad!));
    }
}
