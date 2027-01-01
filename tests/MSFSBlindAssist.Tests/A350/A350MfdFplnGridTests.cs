using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 09 Task 3 (question 13, the owner, 2026-10-31): the F-PLN reads as the A380 window's fixed 40-cell grid, so a braille
/// display shows a whole row and the columns line up: ident 8, airway 6, track 5, distance 4, speed 5, altitude 7, time 5, each
/// padded with spaces and a value that fills its cell followed by one space (never cut), literal screen values (a ditto, a
/// constraint's star), the descent FPA as a suffix, one column-header line above the first waypoint; then the row's colour, and
/// after it what the grid cannot hold: the ident's symbol, and a cell drawn in another colour than its row. The 2.0.0 captures are the
/// stand at EDHI with the route to LFBO (no SID picked: no constraint is drawn on them).</summary>
public class A350MfdFplnGridTests
{
    private static IReadOnlyList<MfdLine> Lines(string fixture) => A350MfdFixtures.Lines(fixture);

    private static List<string> Rows(string fixture) => Lines(fixture).Where(l => l.Kind == "waypoint").Select(l => l.Spoken).ToList();

    [Fact]
    public void The_flight_plan_reads_as_the_a380s_grid()
    {
        Assert.Equal(new[]
        {
            "EDHI                               00:00, green",
            "IDEKO, green",
            "NIE     N850  183° 22, green",
            "ISPOF   N850  185° 16, green",
            "ROBEG   N850  185° 7, green",
            "PIROT   N850  182° 10, green",
            "LARBU   N850  185° 10, green",
            "WRB     N850  183° 23, green",
        }, Rows("v2_mfd_active_fpln"));
        Assert.Equal(new[]
        {
            "NEMOS         228° 13, green",
            "NINTU         228° 72, green",
            "MEBAK         232° 46, green",
            "REPSI         232° 19, green",
            "LERGA         232° 27, green",
            "MINSO         233° 42, green",
            "NARAK         235° 60, green",
            "LFBO, green",
        }, Rows("v2_mfd_fpln_efob_twind"));
    }

    // The TMPY plan (a hold inserted at IDEKO): every row is yellow.
    [Fact]
    public void The_grid_row_ends_with_its_color()
    {
        var rows = Rows("v2_mfd_fpln_tmpy_hold");
        Assert.Contains("EDHI                               00:00, yellow", rows);
        Assert.Contains("HOLD R, yellow", rows);
        Assert.All(rows, row => Assert.Matches(@", yellow(, |$)", row));
    }

    [Fact]
    public void A_cell_in_another_color_is_said_after_the_rows()
    {
        Assert.Contains(Rows("v2_mfd_fpln_predictions"), r => r.StartsWith("DB570 ", StringComparison.Ordinal) && r.EndsWith(", green, SPD constraint met", StringComparison.Ordinal));
        // The SID as ordered, no prediction yet: the constraint itself is drawn magenta.
        Assert.Contains(Rows("v2_mfd_fpln_arrival_rnp"), r => r.EndsWith("SPD magenta, ALT magenta", StringComparison.Ordinal));
    }

    [Fact]
    public void The_header_line_stands_above_the_first_waypoint()
    {
        var lines = Lines("v2_mfd_active_fpln").ToList();
        int first = lines.FindIndex(l => l.Kind == "waypoint");
        Assert.Equal("FROM          TRK  NM  SPD  ALT    TIME, white", lines[first - 1].Spoken);
        Assert.Equal("text", lines[first - 1].Kind);
        Assert.Single(lines, l => l.Spoken.Contains("TRK  NM", StringComparison.Ordinal));
        // Scrolled down the A350 draws no FROM over the first column: the header's ident cell is blank.
        // The EFOB T.WIND list item, drawn under the headings' row and over the first waypoint's top, reads between them: row by row.
        var scrolled = Lines("v2_mfd_fpln_efob_twind").ToList();
        int firstScrolled = scrolled.FindIndex(l => l.Kind == "waypoint");
        Assert.Equal(("menuitem", "EFOB T.WIND button"), (scrolled[firstScrolled - 1].Kind, scrolled[firstScrolled - 1].Spoken));
        Assert.Equal("              TRK  NM  SPD  ALT    TIME, white", scrolled[firstScrolled - 2].Spoken);
    }

    // OMDB's NABI3F with its predictions, live 2026-12-24: magenta stars at the SID's constraints, a ditto for NABIX's speed.
    [Fact]
    public void A_constraint_star_and_a_ditto_read_as_drawn()
    {
        var rows = Rows("v2_mfd_fpln_predictions");
        Assert.Contains("DB586   NABI3F 242° 4   *220 *6060  00:02, green, SPD constraint met, ALT constraint met", rows);
        Assert.Contains("NABIX   NABI3F 271° 12  \"    FL197  00:09, green", rows);
    }

    // OTHH's TOSN2V into the ILS 34R, live 2026-12-24: the leg's RNP and the ditto marks under it, each on a line of its own,
    // where a screen reader said "quote" or nothing.
    [Fact]
    public void A_ditto_under_LEG_RNP_says_what_it_repeats()
    {
        var lines = Lines("v2_mfd_fpln_arrival_rnp").Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(lines, l => l.TrimStart().StartsWith('"'));
        Assert.Equal(new[] { "LEG RNP as above, white", "LEG RNP as above, white", "LEG RNP 1.00, white", "LEG RNP 1.00, white" },
            lines.Where(l => l.StartsWith("LEG RNP", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_discontinuity_reads_as_one_short_line()
    {
        var lines = Lines("v2_mfd_active_fpln");
        var marker = Assert.Single(lines, l => l.Spoken.Contains("DISCONTINUITY", StringComparison.Ordinal));
        Assert.Equal("DISCONTINUITY, white", marker.Spoken);
        Assert.Equal("DISCONTINUITY, button", A350MfdPage.Shown(marker));   // (Enter opens its menu: DELETE clears it)
    }

    [Theory]
    [InlineData("v2_mfd_active_fpln")]
    [InlineData("v2_mfd_fpln_efob_twind")]
    [InlineData("v2_mfd_fpln_tmpy_hold")]
    public void The_grid_reads_the_same_under_de_DE(string fixture)
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            var english = Lines(fixture).Select(l => l.Spoken).ToList();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(english, Lines(fixture).Select(l => l.Spoken).ToList());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // Review focus: a reading across a frame tears a text (a control character, A350MfdPage.Unreadable); its row reads
    // unreadable after its ident, never a grid with the word in one column and the rest pushed out of line.
    [Fact]
    public void A_torn_grid_line_reads_unreadable()
    {
        var capture = A350MfdFixtures.Own("v2_mfd_active_fpln");
        A350DrawCapture Tear(string text) => capture with
        {
            Texts = capture.Texts.Select(t => t.Text == text ? t with { Text = text[..2] + "\u0001" + text[2..] } : t).ToList(),
        };
        Assert.Contains("EDHI    unreadable, green", A350MfdShapes.ReadCapture(Tear("00:00")).Select(l => l.Spoken));
        Assert.Contains("unreadable, green", A350MfdShapes.ReadCapture(Tear("ISPOF")).Select(l => l.Spoken));
    }

    // The A380 window's RoleWord: an F-PLN row the MFD makes clickable (Enter opens its revision menu) reads "button".
    [Fact]
    public void A_waypoint_row_reads_button_in_the_window()
    {
        var shown = A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_active_fpln"), dark: false).Shown;
        Assert.Contains("NIE     N850  183° 22, button", shown);
        Assert.Contains("FROM          TRK  NM  SPD  ALT    TIME", shown);
    }
}
