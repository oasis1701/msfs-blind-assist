using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 26 Task 1: a display window's rows, as the Fenix's display windows make theirs (`FenixChannelDisplayForm.RowsFor`,
/// `RowToFollow`): never empty, one status row "&lt;display&gt;: not available, &lt;reason&gt;" in place of the content, and the pilot's
/// row followed through a refresh by its leading words.</summary>
public class A350DisplayRowsTests
{
    private static readonly A350DrawCapture Capture = new("EFIS", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(),
        Array.Empty<DrawnElement>(), null, 1);

    private static IReadOnlyList<string> Lines(params string[] lines) => lines;

    [Fact]
    public void A_read_display_shows_its_rows() =>
        Assert.Equal(new[] { "FMA: SPEED", "Altitude 3000 feet" }, A350DisplayRows.For("PFD", Capture, dark: false, _ => Lines("FMA: SPEED", "Altitude 3000 feet")));

    // The owner, 2026-12-20 (check 24, "Dark everywhere"): a dark screen reads as the ND, MFD, mailbox and RMP windows, the Displays
    // panels and the display hotkeys say it, the one sentence (IniBuildsA350Definition.DarkScreen), never "<display>: not available,
    // display off".
    [Fact]
    public void A_dark_display_is_off_whatever_its_draw()
    {
        Assert.Equal(new[] { "Dark: its screen is off or has no power." }, A350DisplayRows.For("PFD", Capture, dark: true, _ => Lines("FMA: SPEED")));
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, A350DisplayRows.For("ISIS", Capture, dark: true, _ => Lines("x")));
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, A350DisplayRows.Status("E/WD", A350DisplayRows.DisplayOff));
    }

    [Fact]
    public void A_display_not_drawn_yet_is_not_read_yet() =>
        Assert.Equal(new[] { "SD: not available, not read yet" }, A350DisplayRows.For("SD", null, dark: false, _ => Lines("ENG")));

    // Re-review M3-M5: why a draw cannot be read is judged on the draw shown (the CTR's own power, the SD's page), after "not read
    // yet" and before the reader; a judge that throws costs the list as a reader does.
    [Fact]
    public void A_draw_that_cannot_be_read_says_why()
    {
        Assert.Equal(new[] { "Dark: its screen is off or has no power." },
            A350DisplayRows.For("SD", Capture, dark: false, _ => Lines("ENG"), unread: _ => A350DisplayRows.DisplayOff));
        Assert.Equal(new[] { "SD: not available, not read yet" },
            A350DisplayRows.For("SD", Capture, dark: false, _ => Lines("ENG"), unread: _ => A350DisplayRows.NotReadYet));
        Assert.Equal(new[] { "ENG" }, A350DisplayRows.For("SD", Capture, dark: false, _ => Lines("ENG"), unread: _ => null));
        var reported = new List<string>();
        Assert.Equal(new[] { "SD: not available, read failed" },
            A350DisplayRows.For("SD", Capture, dark: false, _ => Lines("ENG"), reported.Add, unread: _ => throw new InvalidOperationException("torn")));
        Assert.Equal("read failed: InvalidOperationException: torn", Assert.Single(reported));
    }

    [Fact]
    public void A_display_drawing_nothing_shows_nothing() =>
        Assert.Equal(new[] { "ISIS: not available, nothing shown" }, A350DisplayRows.For("ISIS", Capture, dark: false, _ => Lines()));

    [Fact]
    public void A_null_row_is_nothing_shown_never_a_crash() =>
        Assert.Equal(new[] { "ISIS: not available, nothing shown" }, A350DisplayRows.For("ISIS", Capture, dark: false, _ => new string[] { "A", null! }));

    [Fact]
    public void A_read_that_throws_is_read_failed_and_reported()
    {
        var reported = new List<string>();
        var rows = A350DisplayRows.For("E/WD", Capture, dark: false, _ => throw new InvalidOperationException("torn"), reported.Add);
        Assert.Equal(new[] { "E/WD: not available, read failed" }, rows);
        Assert.Equal(new[] { "read failed: InvalidOperationException: torn" }, reported);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_status_rows_read_the_same_under_a_comma_decimal_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(new[] { "Dark: its screen is off or has no power." }, A350DisplayRows.For("SND", Capture, dark: true, _ => Lines()));
            Assert.Equal(new[] { "SND: not available, not read yet" }, A350DisplayRows.For("SND", null, dark: false, _ => Lines()));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // A display the aircraft is built without (the SND, the livery's choice on 2.0.0) says why before anything else.
    [Fact]
    public void An_unavailable_display_says_why_before_it_is_dark() =>
        Assert.Equal(new[] { "SND: not available, " + MSFSBlindAssist.Aircraft.A350.A350Options.StandbyNavigationDisplayNotFitted },
            A350DisplayRows.For("SND", Capture, dark: true, _ => Lines("x"), unavailable: MSFSBlindAssist.Aircraft.A350.A350Options.StandbyNavigationDisplayNotFitted));

    [Fact]
    public void A_status_row_is_known_as_one()
    {
        Assert.True(A350DisplayRows.IsStatusRow("PFD", Lines("PFD: not available, not read yet")));
        Assert.False(A350DisplayRows.IsStatusRow("PFD", Lines("PFD: not available, not read yet", "Altitude 3000 feet")));
        Assert.False(A350DisplayRows.IsStatusRow("PFD", Lines("Altitude 3000 feet")));
        Assert.False(A350DisplayRows.IsStatusRow("ND", Lines("PFD: not available, not read yet")));
        // The dark sentence is a status row too: nobody's row to follow.
        Assert.True(A350DisplayRows.IsStatusRow("PFD", A350DisplayRows.For("PFD", Capture, dark: true, _ => Lines("FMA: SPEED"))));
        Assert.False(A350DisplayRows.IsStatusRow("PFD", Lines(MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen, "Altitude 3000 feet")));
    }

    [Fact]
    public void A_row_whose_value_changed_is_followed_by_its_words() =>
        Assert.Equal(2, A350DisplayRows.RowToFollow(Lines("FMA: SPEED", "Speed 250 knots", "Altitude -64 feet, STD"), "Altitude -63 feet, STD", 1));

    [Fact]
    public void An_exact_row_wins_the_nearest_to_the_cursor() =>
        Assert.Equal(3, A350DisplayRows.RowToFollow(Lines("WPT", "Altitude 3000 feet", "WPT", "WPT"), "WPT", 3));

    [Fact]
    public void A_row_sharing_no_word_is_not_followed() =>
        Assert.Equal(-1, A350DisplayRows.RowToFollow(Lines("FMA: SPEED", "Heading 094"), "Altitude 3000 feet", 0));

    [Fact]
    public void No_row_followed_is_none() => Assert.Equal(-1, A350DisplayRows.RowToFollow(Lines("A"), null, 0));

    [Fact]
    public void The_row_with_more_leading_words_in_common_wins() =>
        Assert.Equal(1, A350DisplayRows.RowToFollow(Lines("Altitude 3000 feet", "Altitude target 5000 feet"), "Altitude target 6000 feet", 0));
}
