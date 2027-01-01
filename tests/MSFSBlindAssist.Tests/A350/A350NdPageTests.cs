using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// The ND's own controls, live at VCBI 2026-10-30: the map's click menu and the function button's four tabs, as the iniBuilds
// ANF and BTV guides name them. Each line carries where a click lands, in the ND's own coordinates. Plan v2-04 Task 5: on 2.0.0 the ND
// is read from its own capture (the same coordinates on either side, no side to place it), its mode and range from what it draws; a
// test whose state no 2.0.0 capture holds yet is skipped with the capture it needs, its expected sentences kept.
public class A350NdPageTests
{
    /// <summary>The ND's own capture in a whole inner unit capture.</summary>
    private static A350DrawCapture Nd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    private static IReadOnlyList<MfdLine> Lines(string fixture) => A350NdPage.Read(Nd(fixture));

    /// <summary>The ND without its vertical display's texts, for a target recorded low on the map: under the vertical display it is not on the
    /// screen (<see cref="A350GroundDisplays.TrafficHidden"/>).</summary>
    internal static A350DrawCapture Uncovered(A350DrawCapture nd) =>
        nd with { Texts = nd.Texts.Take(A350GroundDisplays.CoverOf(nd.Texts) is >= 0 and var cover ? cover : nd.Texts.Count).ToList() };

    private static MfdLine Line(IReadOnlyList<MfdLine> lines, string spoken) => lines.Single(l => l.Spoken == spoken);

    private const string NeedsRoute = "needs a 2.0.0 capture: a flight plan on a range map (its waypoints, the TO waypoint's block)";

    // ---- Each mode, as drawn on the stand at EDHI (2.0.0, 10 NM) ----

    // Reviewed line by line against the captures (plan v2-04 Task 5): the corners, the receiver's block on ROSE LS and VOR, the range rings'
    // labels, the vertical display as a block of its own, the messages, the aircraft symbol where the mode puts it, and ALF where it lies.
    // Fix round 1: ROSE NAV's ALF is the map's navaid label, never a TO waypoint (no flight plan); PLAN's, above y 100, reads with its place.
    [Theory]
    [InlineData("v2_nd_cpt_ls_10", "Range rings: 2.5, 5, cyan|Receiver: ILS2, 108.10, course 046, magenta|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button")]
    [InlineData("v2_nd_cpt_vor_10", "Range rings: 2.5, 5, cyan|Receiver: VOR1, 0.00, course ---, ALF, cyan|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button")]
    [InlineData("v2_nd_cpt_nav_10", "Range rings: 2.5, 5, cyan|Vertical display range: 0 1.25 2.5 3.75 5, cyan|Vertical display altitudes: 1500 1000 500 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button|Navaid ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_arc_10", "Range rings: 5, 7.5, cyan|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button|Navaid ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_plan_10", "Range rings: 2.5, 5, cyan|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Navaid ALF, cyan: north east, 8.3 NM from the map's center")]
    public void Each_mode_reads_its_lines(string fixture, string expected)
    {
        var corners = new[] { "Ground speed: 0, green", "True airspeed: ---, green", "Wind: ---/---, green" };
        Assert.Equal(corners.Concat(expected.Split('|')), Lines(fixture).Select(l => l.Spoken));
    }

    // Fix round 1: one scale for the map's names in every mode. ALF lies the same pixels from the aircraft in ARC 10 and ROSE NAV 10 (and from
    // PLAN's centre, the aircraft with no flight plan): it reads the same distance on both sides, and at 20 NM. PLAN is north up, so its
    // place is a compass point from the map's centre (1.2.8's wording) where the others say a clock direction.
    [Theory]
    [InlineData("v2_nd_cpt_arc_10", "1 o'clock")]
    [InlineData("v2_nd_cpt_nav_10", "1 o'clock")]
    [InlineData("v2_nd_fo_nav_10", "1 o'clock")]
    [InlineData("v2_nd_cpt_plan_10", "north east")]
    [InlineData("v2_nd_cpt_arc_20", "1 o'clock")]
    [InlineData("v2_nd_fo_arc_20", "1 o'clock")]
    public void A_name_reads_the_same_distance_in_every_mode(string fixture, string direction)
    {
        var alf = Assert.Single(Lines(fixture), l => l.Kind == "map" && l.Spoken.StartsWith("Navaid ALF, cyan: ", StringComparison.Ordinal));
        var place = System.Text.RegularExpressions.Regex.Match(alf.Spoken, @"^Navaid ALF, cyan: (.+), ([\d.]+) NM");
        Assert.True(place.Success, alf.Spoken);
        Assert.Equal(direction, place.Groups[1].Value);
        Assert.InRange(double.Parse(place.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 8.1, 8.5);
    }

    // The ruling on plan v2-04 Task 5: the range and the mode are read from what the display draws (its range rings' labels and its
    // compass, the airport map's scale label), the side's knobs only where it draws neither (the airport map loading).
    [Theory]
    [InlineData("v2_nd_cpt_ls_10", 0, 5)]
    [InlineData("v2_nd_cpt_vor_10", 1, 5)]
    [InlineData("v2_nd_cpt_nav_10", 2, 5)]
    [InlineData("v2_nd_cpt_arc_10", 3, 5)]
    [InlineData("v2_nd_cpt_plan_10", 4, 5)]
    [InlineData("v2_nd_cpt_arc_20", 3, 6)]
    [InlineData("v2_nd_cpt_arc_40", 3, 7)]
    [InlineData("v2_nd_cpt_arc_80", 3, 8)]
    [InlineData("v2_nd_cpt_arc_160", 3, 9)]
    [InlineData("v2_nd_cpt_arc_320", 3, 10)]
    [InlineData("v2_nd_fo_arc_20", 3, 6)]
    [InlineData("v2_nd_fo_nav_10", 2, 5)]
    [InlineData("v2_nd_cpt_arc_anf_0_5", 3, 1)]
    [InlineData("v2_nd_cpt_arc_anf_1", 3, 2)]
    [InlineData("v2_nd_cpt_arc_anf_2", 3, 3)]
    [InlineData("v2_nd_cpt_arc_anf_5", 3, 4)]
    [InlineData("v2_nd_cpt_plan_zoom_airport", 4, 0)]
    public void The_nd_range_and_mode_read_from_the_display(string fixture, int mode, int range)
    {
        var nd = Nd(fixture);
        Assert.Equal(mode, A350NdPage.ModeOf(nd));
        Assert.Equal(range, A350NdPage.RangeOf(nd));
        // The knobs, wrong here, never outrank what is drawn: the same lines either way.
        Assert.Equal(A350NdPage.Read(nd).Select(l => l.Spoken), A350NdPage.Read(nd, mode: (mode + 1) % 5, range: 10 - range).Select(l => l.Spoken));
    }

    [Fact]
    public void The_knobs_are_taken_where_the_nd_draws_no_mode_or_range()
    {
        var loading = Nd("v2_nd_cpt_arc_zoom_loading");
        Assert.Null(A350NdPage.ModeOf(loading));
        Assert.Null(A350NdPage.RangeOf(loading));
        Assert.Contains(A350NdPage.Read(loading, mode: 3, range: 2), l => l.Spoken == "ARPT MAP LOADING, white");
    }

    // Plan v2-04 Task 5's review focus: no reader takes a side to place a display. The first officer's ND (left on its unit, origin -9)
    // and the captain's (right, origin 841) read the same where they show the same, and one capture moved to the other side's place reads
    // the same in every line and click.
    [Fact]
    public void Both_sides_read_the_same_fixture_the_same()
    {
        static IEnumerable<(string, string, float, float)> Of(IReadOnlyList<MfdLine> lines) => lines.Select(l => (l.Kind, l.Spoken, l.ClickX, l.ClickY));
        Assert.Equal(Of(Lines("v2_nd_cpt_nav_10")), Of(Lines("v2_nd_fo_nav_10")));
        Assert.Equal(A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_nav_10")), A350GroundDisplays.ReadNd(Nd("v2_nd_fo_nav_10")));

        // The first officer's unit with its ND moved to where the captain's unit draws its ND (841 to the right of its left edge).
        var unit = A350Fixtures.Capture("v2_nd_fo_nav_10.json");
        var display = unit.Displays!.Single(d => d.Class == "ND");
        float dx = 841 - display.OriginX;
        var moved = unit with
        {
            Texts = unit.Texts.Select(t => t.Display == display.Ptr ? t with { X = t.X + dx } : t).ToList(),
            Frames = unit.Frames.Select(f => f.Display == display.Ptr ? f with { X = f.X + dx } : f).ToList(),
            Elements = unit.Elements.Select(e => e.Display == display.Ptr ? e with { X = e.X + dx, RectX = e.RectX + dx } : e).ToList(),
            Shapes = unit.Shapes?.Select(s => s.Display == display.Ptr ? s with { X0 = s.X0 + dx, X1 = s.X1 + dx, PatternX = s.PatternX + dx } : s).ToList(),
            Displays = unit.Displays!.Select(d => d.Ptr == display.Ptr ? d with { OriginX = 841 } : d).ToList(),
        };
        var own = A350UnitSplit.Split(moved).Single(s => s.Display.Class == "ND").Own;
        Assert.Equal(Of(Lines("v2_nd_fo_nav_10")), Of(A350NdPage.Read(own)));
        Assert.Equal(A350GroundDisplays.ReadNd(Nd("v2_nd_fo_nav_10")), A350GroundDisplays.ReadNd(own));
    }

    // A dark ND (its unit off or its own draw empty) reads dark in the window, and draws nothing for the status display or the call-outs.
    [Fact]
    public void A_dark_nd_reads_dark()
    {
        var drawnNothing = Nd("v2_nd_cpt_arc_20") with { Texts = Array.Empty<DrawnText>(), Elements = Array.Empty<DrawnElement>(), Shapes = Array.Empty<DrawnShape>() };
        Assert.True(A350UnitSplit.DrewNothing(drawnNothing));
        Assert.Empty(A350GroundDisplays.ReadNd(drawnNothing));
        Assert.False(A350GroundDisplays.NdDrawsText(drawnNothing));
        var dark = MSFSBlindAssist.Forms.A350.A350NdWindow.PageLines(drawnNothing, dark: true);
        Assert.Empty(dark.Lines);
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, dark.Shown);
        // Dark wins over a capture the window still holds, and over a screen shown elsewhere.
        var stillHeld = MSFSBlindAssist.Forms.A350.A350NdWindow.PageLines(Nd("v2_nd_cpt_arc_20"), dark: true, said: "On the captain's outer screen.");
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, stillHeld.Shown);
        // The inner left unit off starts no ND at all.
        Assert.Null(A350Fixtures.OwnOf("v2_unit_inner_left_off.json", "ND"));
    }

    // A moved ND's window starts with where it is shown (the plan's exact copy).
    [Fact]
    public void A_moved_nd_says_where_it_is_shown_first()
    {
        var page = MSFSBlindAssist.Forms.A350.A350NdWindow.PageLines(Nd("v2_nd_cpt_arc_20"), dark: false, said: "On the captain's outer screen.");
        Assert.Equal("On the captain's outer screen.", page.Shown[0]);
        Assert.Equal("Ground speed: 0, green", page.Shown[1]);
    }

    // ---- Traffic ----

    // Traffic on the ND (an AI A320 passing overhead in the cruise, live 2026-10-30): the relative altitude in hundreds of feet beside its
    // symbol, over it when above, under it when below. It says what it is and, in the window, where.
    // 2.0.0, the arrival to OTHH: ARC 40 NM. Its climb or descent arrow: the tests below.
    [Fact]
    public void Traffic_says_how_far_above_and_where()
    {
        var lines = Lines("v2_unit_inner_left_flight1_170").Select(l => l.Spoken).ToList();
        Assert.Contains(lines, l => l.StartsWith("Traffic QTR1157, 2100 feet below, climbing: 1 o'clock, 34 NM", StringComparison.Ordinal) && l.EndsWith(", white", StringComparison.Ordinal));
        Assert.Contains(A350NdPage.Read(Uncovered(Nd("v2_nd_navaid_min"))), l => l.Spoken.StartsWith("Traffic A6-HVS, 1200 feet above, descending: 4 o'clock, 21 NM", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("-21", StringComparison.Ordinal) || l.StartsWith("-26", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("+07", "700 feet above")]
    [InlineData("-13", "1300 feet below")]
    [InlineData("+00", "at the same level")]
    [InlineData("-00", "at the same level")]
    public void Traffic_altitude_in_words(string drawn, string said) => Assert.Equal(said, A350NdMap.TrafficAltitude(drawn));

    [Fact]
    public void The_status_display_says_traffic_too()
    {
        Assert.Contains("Traffic QTR1157, 2100 feet below, climbing, speed 177, white", A350GroundDisplays.ReadNd(Nd("v2_unit_inner_left_flight1_170")));
    }

    // Live 2026-12-26, the climb out of OTHH: QTR829 stood at the map's foot, where the vertical display covers it, and the cockpit picture
    // did not show it. Its figure is off the screen's foot there (y 1045) and its name on it (1006), which then read as a place on the map.
    // The same traffic 80 px higher lies behind the display whole; 500 px higher it is clear of it.
    [Theory]
    [InlineData(0, false)]
    [InlineData(80, false)]
    [InlineData(500, true)]
    public void Traffic_behind_the_vertical_display_is_not_said(int up, bool said)
    {
        var drawn = Nd("v2_nd_traffic_behind_vd");
        var parts = drawn.Texts.Where(t => t.Text.Trim() is "-12" or "QTR829" or "187").ToList();
        Assert.Equal(3, parts.Count);
        var nd = drawn with { Texts = drawn.Texts.Select(t => parts.Contains(t) ? t with { Y = t.Y - up } : t).ToList() };
        foreach (var lines in new[] { A350NdPage.Read(nd, mode: 3, range: 5).Select(l => l.Spoken).ToList(), A350GroundDisplays.ReadNd(nd).ToList() })
        {
            Assert.Equal(said, lines.Any(l => l.StartsWith("Traffic QTR829, 1200 feet below", StringComparison.Ordinal)));
            Assert.Equal(said, lines.Any(l => l.Contains("QTR829", StringComparison.Ordinal)));
        }
    }

    // On the stand at OMDB: the arrow right of the figure says which way the traffic is moving.
    [Theory]
    [InlineData("v2_nd_navaid_min", "Traffic A6-UEW, 2300 feet above, climbing: 7 o'clock, ")]
    [InlineData("v2_nd_navaid_min", "Traffic A6-HVS, 1200 feet above, descending: 4 o'clock, ")]
    public void Traffic_says_which_way_it_is_moving(string fixture, string starts)
    {
        Assert.Contains(A350NdPage.Read(Uncovered(Nd(fixture))), l => l.Spoken.StartsWith(starts, StringComparison.Ordinal) && l.Spoken.EndsWith(", white", StringComparison.Ordinal));
    }

    // SURV TRAFFIC's FLT ID DISPLAY ON ND: the target's flight ID and, under it, its speed and wake category, on the other side of the symbol
    // from the figure (live 2026-10-30). It read as a map name of its own and a bare "381 M".
    // The wake category is drawn for few targets (UAE9825, "H", in the climb).
    [Theory]
    [InlineData("v2_nd_navaid_min", "Traffic A6-HVS, 1200 feet above", ", speed 81, white")]
    [InlineData("v2_unit_inner_left_flight1_170", "Traffic QTR269, 2600 feet below", ", speed 194, white")]
    [InlineData("v2_pfd_cpt_doh_climb_heavy", "Traffic UAE9825, 2300 feet above", ", speed 336, wake H, white")]
    public void Traffic_says_its_flight_id_speed_and_wake(string fixture, string starts, string ends)
    {
        var lines = A350NdPage.Read(Uncovered(Nd(fixture)));
        Assert.Contains(lines, l => l.Spoken.StartsWith(starts, StringComparison.Ordinal) && l.Spoken.EndsWith(ends, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("A6-", StringComparison.Ordinal) || l.Spoken.StartsWith("QTR", StringComparison.Ordinal) || l.Spoken.StartsWith("UAE", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l.Spoken, @"^\d+\s+[A-Z]\b"));
    }

    // Final review: with FLT ID off, a waypoint's name that happens to lie there is no flight ID. On 2.0.0 the target is drawn into the
    // stand's ARC 20 map (no traffic capture yet): a figure, and a name where a flight ID would stand, with no speed under it.
    [Fact]
    public void A_name_beside_a_target_with_no_speed_under_it_is_no_flight_id()
    {
        var capture = Nd("v2_nd_cpt_arc_20");
        var figure = new DrawnText("+09", 500, 400, 500, 400, 0, A350Rgba.Of("white"));
        var name = figure with { Text = "BASUR", X = figure.X - 26, Y = figure.Y + 21, LocalX = figure.X - 26, LocalY = figure.Y + 21, Colour = A350Rgba.Of("green") };
        var lines = A350NdPage.Read(capture with { Texts = capture.Texts.Append(figure).Append(name).ToList() });
        Assert.Contains(lines, l => l.Spoken.StartsWith("Traffic 900 feet above", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Spoken.StartsWith("BASUR", StringComparison.Ordinal));
    }

    // ---- The airport map and its panel ----

    // The ruling on plan v2-04 Task 5: the airport navigation's scale and zoom read their own texts as 1.2.8's airport view did. On the
    // stand at EDHI at each zoom (2.0.0): the airport, the map's range as its label says it, the names by kind and where they lie.
    [Theory]
    [InlineData("v2_nd_cpt_arc_anf_0_5", "Map range: 0.5 NM, cyan", "Taxiway I-Blue, yellow: 8 o'clock, 35 m")]
    [InlineData("v2_nd_cpt_arc_anf_1", "Map range: 1 NM, cyan", "Taxiway D North, yellow: 4 o'clock, 825 m")]
    [InlineData("v2_nd_cpt_plan_zoom_airport", "Map range: 0.1 NM, cyan", "Stand 120, cyan: south east, 230 m from the map's center")]
    public void The_airport_view_reads_at_the_stand(string fixture, string range, string name)
    {
        var lines = Lines(fixture);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "Airport: FINKENWERDER EDHI XFW");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == range);
        var map = Line(lines, name);
        Assert.Equal("map", map.Kind);
        Assert.InRange(map.ClickX, 0, 836);
        Assert.InRange(map.ClickY, 0, 786);
        // No range map's lines on the airport map: no range rings, no vertical display, no aircraft symbol to click.
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("Range rings", StringComparison.Ordinal) || l.Spoken.StartsWith("Vertical display", StringComparison.Ordinal)
            || l.Spoken == A350NdPage.AircraftSymbol);
    }

    [Fact]
    public void The_airport_map_loading_says_so()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_arc_zoom_loading"), mode: 3, range: 1).Select(l => l.Spoken).ToList();
        Assert.Contains("ARPT MAP LOADING, white", lines);
        Assert.Contains(A350NdPage.FunctionButton, lines);
    }

    // The menu at runway 10's name at TJSJ (2.0.0, 2026-12-22, PLAN at the 2 NM zoom, the aircraft parked away from it).
    [Fact]
    public void A_pop_up_menu_reads_its_items()
    {
        var lines = Lines("v2_nd_cpt_plan_zoom_map_menu");
        var menu = lines.Where(l => l.Kind == "menu").ToList();
        Assert.Equal(new[]
        {
            "SET LDG RWY", "DECLUTTER RWY, grey", "ADD CROSS", "ADD FLAG", "MAP DATA", "ERASE ALL CROSSES, grey", "ERASE ALL FLAGS, grey",
            "CENTER ON ACFT",
        }, menu.Select(l => l.Spoken));
        var add = Line(lines, "ADD CROSS");
        Assert.Equal(217 + 140, add.ClickX);      // its rectangle in the ND's own coordinates
        Assert.Equal(491 + 20, add.ClickY);
        Assert.Equal("menu", lines[0].Kind);      // an open menu comes first
    }

    // The airport not in the active F-PLN ("ARPT NOT IN ACTIVE F-PLN", TJSJ, 2026-12-22): SET LDG RWY is drawn grey.
    [Fact]
    public void Set_ldg_rwy_reads_grey_with_the_airport_not_in_the_flight_plan()
    {
        var lines = Lines("v2_nd_cpt_plan_zoom_map_menu_not_in_fpln").Select(l => l.Spoken).ToList();
        Assert.Equal("SET LDG RWY, grey", lines[0]);
        Assert.Contains("ARPT NOT IN ACTIVE F-PLN, white", lines);
    }

    [Fact]
    public void The_function_button_is_a_line_wherever_it_sits()
    {
        var open = Line(Lines("v2_nd_cpt_arc_anf_1"), A350NdPage.FunctionButton);
        Assert.Equal((723 + 25.5f, 765 + 21f), (open.ClickX, open.ClickY));
    }

    [Fact]
    public void The_function_button_reads_closed_at_the_bottom()
    {
        var closed = Line(Lines("v2_nd_cpt_plan_zoom_map_menu"), A350NdPage.FunctionButton);
        Assert.Equal((723 + 25.5f, 972 + 21f), (closed.ClickX, closed.ClickY));
    }

    [Theory]
    [InlineData("v2_nd_cpt_arc_20")]
    [InlineData("v2_nd_cpt_plan_10")]
    [InlineData("v2_nd_fo_nav_10")]
    public void There_is_no_function_button_without_the_airport_map(string fixture)
    {
        Assert.DoesNotContain(Lines(fixture), l => l.Spoken == A350NdPage.FunctionButton);
    }

    [Fact]
    public void The_tabs_read_in_order_and_say_which_is_up()
    {
        var tabs = Lines("v2_nd_cpt_arc_anf_1").Where(l => l.Kind == "tab").ToList();
        Assert.Equal(new[] { "MAP DATA tab, selected", "LANDING tab", "ARPT SEL tab", "STATUS tab" }, tabs.Select(l => l.Spoken));
        Assert.InRange(tabs[1].ClickX, 288, 291);
        Assert.InRange(tabs[1].ClickY, 786, 788);
    }

    [Fact]
    public void The_landing_tab_says_it_is_up()
    {
        var tabs = Lines("v2_nd_cpt_plan_zoom_landing_tab_none").Where(l => l.Kind == "tab").ToList();
        Assert.Equal(new[] { "MAP DATA tab", "LANDING tab, selected", "ARPT SEL tab", "STATUS tab" }, tabs.Select(l => l.Spoken));
    }

    [Fact]
    public void The_other_tabs_say_they_are_up()
    {
        Assert.Contains(Lines("v2_nd_tab_arptsel"), l => l.Spoken == "ARPT SEL tab, selected");
        Assert.Contains(Lines("v2_nd_tab_status"), l => l.Spoken == "STATUS tab, selected");
    }

    // The LANDING tab at TJSJ (2.0.0, 2026-12-22): with no landing runway, then holding runway 10 (SET LDG RWY on the map).
    [Fact]
    public void The_landing_tab_reads_its_fields_and_figures()
    {
        var lines = Lines("v2_nd_cpt_plan_zoom_landing_tab_none");
        Assert.Equal("button", Line(lines, "MODIFY RWY button").Kind);
        var code = Line(lines, "LDG PERF CODE: DRY-6, cyan");
        Assert.Equal("field", code.Kind);
        Assert.Equal((604.5f, 849f), (code.ClickX, code.ClickY));   // the text box in the dropdown's box
        var exit = Line(lines, "BTV EXIT AT: none M FROM THRESHOLD, grey");
        Assert.Equal("field", exit.Kind);
        Assert.Equal((219 + 71.5f, 961 + 19.5f), (exit.ClickX, exit.ClickY));
        Assert.Contains("RWY: none, green; ROW LDG DIST: none, green", lines.Where(l => l.Kind == "text").Select(l => l.Spoken));
        var held = Lines("v2_nd_cpt_plan_zoom_landing_tab_10").Select(l => l.Spoken).ToList();
        Assert.Contains("RWY: 10 2440 M, green; ROW LDG DIST: 1490 M, green", held);
        Assert.Contains("BTV EXIT AT: none M FROM THRESHOLD, cyan", held);
        Assert.Equal("10", MSFSBlindAssist.Aircraft.A350.A350BtvArming.LandingTabRunway(Lines("v2_nd_cpt_plan_zoom_landing_tab_10")));
    }

    // OTHH, 2026-12-24, nothing entered: "RWY, white; none none, green; M, cyan; ROW LDG DIST:, white; none, green; M, cyan".
    [Fact]
    public void An_empty_landing_tab_reads_its_names_with_none()
    {
        var lines = Lines("v2_nd_tab_landing_empty");
        Assert.Equal("text", Line(lines, "RWY: none, green; ROW LDG DIST: none, green").Kind);
        Assert.Null(MSFSBlindAssist.Aircraft.A350.A350BtvArming.LandingTabRunway(lines));
    }

    // The runway's lengths read "RWY 34L TORA, white; 4250, green; M, grey" (OTHH, 2026-12-24). The rows stay where they were.
    [Fact]
    public void Map_datas_runway_lengths_read_as_names_and_values()
    {
        var lines = Lines("v2_nd_mapdata_34l").Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "RWY 34L TORA: 4250 M, green", "OTHER", "LDA: 4250 M, green" }, lines.SkipWhile(l => !l.StartsWith("RWY 34L", StringComparison.Ordinal)).Take(3));
    }

    // ADD CROSS with 34L picked (OTHH, 2026-12-24): the cross stands at the middle of the runway, under the function panel here.
    [Fact]
    public void A_cross_set_on_a_runway_reads_what_it_marks_and_where()
    {
        Assert.DoesNotContain(Lines("v2_nd_mapdata_34l"), l => l.Spoken.StartsWith("Cross", StringComparison.Ordinal));
        var cross = Assert.Single(Lines("v2_nd_mapdata_cross"), l => l.Spoken.StartsWith("Cross", StringComparison.Ordinal));
        Assert.Equal("Cross on runway 16R/34L: 6 o'clock, 1.5 km, off the screen", cross.Spoken);
        Assert.Equal("text", cross.Kind);
        // On the map and clear of the panel it is a place to press, as a name is; so is a flag (its sprite at 679,100, v2_nd_cross_flag).
        var nd = Nd("v2_nd_mapdata_cross");
        var drawn = nd.Shapes!.Single(s => s.PatternW == 930 && s.PatternH == 400 && Math.Abs(s.X1 - s.X0 - 23) < 0.5f && Math.Abs(s.Y1 - s.Y0 - 23) < 0.5f);
        var l2 = Lines("v2_nd_mapdata_cross").Single(l => l.Spoken.StartsWith("Taxiway L2,", StringComparison.Ordinal));
        DrawnShape At(DrawnShape s, float x, float y, float w, float h, float atlasX, float atlasY) => s with
        {
            X0 = x - w / 2, X1 = x + w / 2, Y0 = y - h / 2, Y1 = y + h / 2,
            PatternX = x - w / 2 - atlasX, PatternY = y - h / 2 - atlasY,
        };
        var marks = A350NdPage.Read(nd with { Shapes = new[] { At(drawn, l2.ClickX, l2.ClickY, 23, 23, 712, 101), At(drawn, 100, 300, 18, 26, 679, 100) } });
        Assert.Equal("map", Assert.Single(marks, l => l.Spoken.StartsWith("Cross on taxiway L2: 4 o'clock, ", StringComparison.Ordinal)).Kind);
        Assert.Equal("map", Assert.Single(marks, l => l.Spoken.StartsWith("Flag: ", StringComparison.Ordinal)).Kind);
    }

    // OMDB B1, 2026-12-25, the STATUS tab open: Enter on "Stand B2" opened the menu of the flight plan's OMDB30R. Its name and its last
    // item, DATA (the draw's last control), read twenty rows lower among the map's texts: nothing said which point DELETE takes.
    [Fact]
    public void A_points_menu_reads_whole_under_its_name_with_the_function_panel_open()
    {
        var lines = Lines("v2_nd_wpt_menu");
        Assert.Equal(new[] { "Menu of OMDB30R, green", "FROM P.POS DIR TO *", "INSERT NEXT WPT", "DELETE *", "DATA", "MAP DATA tab" }, lines.Take(6).Select(l => l.Spoken));
        Assert.Equal(("menu", 522d, 561d), (lines[4].Kind, Math.Round(lines[4].ClickX), Math.Round(lines[4].ClickY)));
        Assert.DoesNotContain(lines, l => l.Spoken is "OMDB30R, green" or "DATA, white");
    }

    // On the arc the draw holds the open menu twice, at one place (OMDB, 2026-12-25).
    // One click at OMDB B1 opened the map's menu and, over it, the menu of OMDB30R (2026-12-25): read as one, DELETE had no name, and
    // the middle of its row lies on ADD CROSS too.
    [Fact]
    public void Two_menus_over_each_other_read_one_after_the_other_and_no_press_falls_on_both()
    {
        var nd = Nd("v2_nd_two_menus");
        var lines = A350NdPage.WithClose(A350NdPage.Read(nd));
        Assert.Equal(new[]
        {
            "Menu of OMDB30R, green", "FROM P.POS DIR TO *", "INSERT NEXT WPT", "DELETE *", "DATA",
            "Menu of the map", "SET LDG RWY, grey", "DECLUTTER RWY, grey", "ADD CROSS", "ADD FLAG", "MAP DATA", "ERASE ALL CROSSES, grey",
            "ERASE ALL FLAGS, grey", "CENTER ON ACFT, grey", "Close menu", "MAP DATA tab, selected",
        }, lines.Take(16).Select(l => l.Spoken));
        var boxes = nd.Elements.Where(e => e.Class == "DropdownButtonUI").ToList();
        Assert.All(lines.Where(l => l.Kind == "menu"), l =>
            Assert.Single(boxes, b => l.ClickX > b.X && l.ClickX < b.X + b.RectW && l.ClickY > b.Y && l.ClickY < b.Y + b.RectH));
        Assert.Equal(0, A350NdPage.SelectionFor(A350NdPage.Read(Nd("v2_nd_cross_flag")), lines));
    }

    [Fact]
    public void A_menu_drawn_twice_reads_once()
    {
        var lines = Lines("v2_nd_arc_wpt_menu");
        Assert.Equal(new[] { "Menu of DB586, green", "FROM P.POS DIR TO *", "INSERT NEXT WPT", "DELETE *" }, lines.Take(4).Select(l => l.Spoken));
        Assert.Equal(3, lines.Count(l => l.Kind == "menu"));
    }

    // The aircraft's own menu there: one item, which is the draw's last control.
    [Fact]
    public void The_aircraft_positions_menu_is_a_menu()
    {
        var lines = Lines("v2_nd_after_menu");
        Assert.Equal(new[] { "Menu of P.POS, white", "DIR TO", "MAP DATA tab, selected" }, lines.Take(3).Select(l => l.Spoken));
        Assert.Equal(("menu", 404d, 547d), (lines[1].Kind, Math.Round(lines[1].ClickX), Math.Round(lines[1].ClickY)));
        Assert.DoesNotContain(lines, l => l.Spoken is "P.POS, white" or "DIR TO, white");
        Assert.Contains("Menu of P.POS, white", A350NdPage.Panel(Nd("v2_nd_after_menu")));
    }

    // A menu's last item in amber is the menu's, never a message of the ND.
    [Fact]
    public void A_menus_last_item_is_no_nd_message()
    {
        var nd = Nd("v2_nd_after_menu");
        var amber = nd with { Texts = nd.Texts.Select(t => t.Text == "DIR TO" ? t with { Colour = A350Rgba.Of("amber") } : t).ToList() };
        Assert.Equal(new[] { ("NAV ACCUR DOWNGRADED", "amber") }, A350GroundDisplays.NdMessages(amber));
    }

    // Both marks of 2.0.0 by their own places in its atlas (this flag's at 679,100): another sprite of the flag's size is no flag.
    [Fact]
    public void The_flag_is_known_by_its_place_in_the_atlas()
    {
        var nd = Nd("v2_nd_cross_flag");
        var said = Lines("v2_nd_cross_flag").Select(l => l.Spoken).ToList();
        Assert.Contains("Cross: 2 o'clock, 1.5 km, off the screen", said);
        Assert.Contains("Flag: 2 o'clock, 1.5 km, off the screen", said);
        Assert.Contains("DEL CROSS button", said);
        var other = nd with { Shapes = nd.Shapes!.Select(s => s.PatternW == 930 && Math.Abs(s.X1 - s.X0 - 18) < 0.5f ? s with { PatternX = s.PatternX + 200 } : s).ToList() };
        Assert.DoesNotContain(A350NdPage.Read(other), l => l.Spoken.StartsWith("Flag", StringComparison.Ordinal));
    }

    // With OMDB30R's menu open, Enter on Taxiway Y brought the map's own menu, and the selection stayed on Taxiway Y with nothing said.
    [Fact]
    public void Another_menu_takes_the_selection_as_a_first_one_does()
    {
        var point = Lines("v2_nd_wpt_menu").ToList();
        var map = Lines("v2_nd_map_menu").ToList();
        int taxiway = point.FindIndex(l => l.Spoken.StartsWith("Taxiway Y,", StringComparison.Ordinal));
        Assert.Equal(0, A350NdPage.SelectionFor(point, map, taxiway));
        Assert.Equal(0, A350NdPage.SelectionFor(map, point, taxiway));
        // Closed, it goes back to Taxiway Y, not to the row the first menu was opened from.
        var from = A350NdPage.OpenedFrom(A350LinePlace.Of(point, 0), point, map, taxiway);
        var closed = Lines("v2_nd_cross_flag").ToList();
        Assert.StartsWith("Taxiway Y,", closed[A350NdPage.SelectionFor(map, closed, 0, from)!.Value].Spoken);

        // The same menu, drawn again: an item turned grey, all of it a few pixels on as the map moves. The pilot's place stands.
        var again = map.Select(l => l.Kind == "menu" ? l with { Spoken = l.Spoken == "ADD FLAG" ? "ADD FLAG, grey" : l.Spoken, ClickX = l.ClickX + 9, ClickY = l.ClickY - 9 } : l).ToList();
        Assert.Null(A350NdPage.SelectionFor(map, again, 3));
        // The same items at another place of the map are another menu.
        var elsewhere = map.Select(l => l.Kind == "menu" ? l with { ClickX = l.ClickX + 95 } : l).ToList();
        Assert.Equal(0, A350NdPage.SelectionFor(map, elsewhere, taxiway));
        // The function panel's list turned by Page Down is the same list.
        var list = Lines("v2_nd_mapdata_rwy_list").ToList();
        var turned = list.Select(l => l.Kind == "menu" ? l with { Spoken = l.Spoken + "X" } : l).ToList();
        Assert.Null(A350NdPage.SelectionFor(list, turned, list.FindIndex(l => l.Kind == "menu")));
    }

    // 34L picked from the open Map item list (OTHH, 2026-12-24): the window stayed at the row number, on "ARPT SEL tab".
    [Fact]
    public void A_pick_from_the_panels_list_goes_back_to_its_field()
    {
        var open = Lines("v2_nd_mapdata_rwy_list").ToList();
        var picked = Lines("v2_nd_mapdata_34l").ToList();
        int item = open.FindIndex(l => l.Kind == "menu" && l.Spoken == "34L");
        Assert.Equal("Map item: 34L, cyan", picked[A350NdPage.SelectionFor(open, picked, item)!.Value].Spoken);
        Assert.Null(A350NdPage.SelectionFor(open, picked, open.FindIndex(l => l.Spoken == "ARPT SEL tab")));   // the pilot had left the list
        Assert.Null(A350NdPage.SelectionFor(open, open, item));
    }

    // A menu of the map's own, and the erase dialog after it, go back to the name they were opened on, wherever the map moved it.
    [Fact]
    public void A_menu_on_the_map_goes_back_to_the_name_it_was_opened_on()
    {
        MfdLine Text(string said) => new("text", said, -1, -1);
        var map = new[] { Text("Ground speed: 0, green"), new MfdLine("map", "Taxiway M9, grey: east, 480 m", 500, 300), new MfdLine("map", "Taxiway L, grey: east, 600 m", 600, 300) };
        var menu = map.Prepend(new MfdLine("menu", "ERASE ALL CROSSES", 520, 340)).Prepend(new MfdLine("menu", "ADD CROSS", 520, 310)).ToList();
        var dialog = new[] { Text("ERASE ALL CROSSES?"), new MfdLine("button", "CANCEL button", 300, 400), new MfdLine("button", "CONFIRM button", 400, 400) }.Concat(map).ToList();
        var after = new[] { map[0], map[2], map[1] with { ClickX = 420, Spoken = "Taxiway M9, grey: east, 300 m" } };

        var from = A350NdPage.OpenedFrom(null, map, menu, 1);
        Assert.Equal(2, A350NdPage.SelectionFor(menu, after, 0, from));
        from = A350NdPage.OpenedFrom(from, menu, dialog, 1);
        Assert.Equal(2, A350NdPage.SelectionFor(dialog, after, 2, from));
        Assert.Null(A350NdPage.OpenedFrom(from, dialog, after, 2));
    }

    [Fact]
    public void The_airport_tab_reads_its_choices_and_the_airport_found()
    {
        var lines = Lines("v2_nd_tab_arptsel");
        Assert.Equal("option", Line(lines, "ICAO, selected").Kind);
        Assert.Equal("option", Line(lines, "IATA").Kind);
        Assert.Equal("option", Line(lines, "CITY NAME").Kind);
        Assert.Equal("field", Line(lines, "Airport: OTHH, green").Kind);
        Assert.Equal("button", Line(lines, "ORIGIN button, grey").Kind);
        Assert.Equal("button", Line(lines, "DEST button, grey").Kind);
        Assert.Equal("button", Line(lines, "ALTN button, grey").Kind);
        Assert.Equal("button", Line(lines, "DISPLAY AIRPORT button, grey").Kind);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "HAMAD INTL, green");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "OTHH DOH, green");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "25°16.4N/051°36.5E, green");
    }

    [Fact]
    public void The_map_data_tab_reads_its_filters_and_marks()
    {
        var lines = Lines("v2_nd_cpt_arc_anf_1");
        Assert.Equal("option", Line(lines, "RWY, selected").Kind);
        Assert.Equal("option", Line(lines, "TWY").Kind);
        Assert.Equal("option", Line(lines, "STAND").Kind);
        Assert.Equal("option", Line(lines, "OTHER").Kind);
        Assert.Equal("field", Line(lines, "Map item: none, cyan").Kind);
        Assert.Equal("button", Line(lines, "ADD CROSS button, grey").Kind);
        Assert.Equal("button", Line(lines, "ADD FLAG button, grey").Kind);
        Assert.Equal("button", Line(lines, "CENTER MAP button, grey").Kind);
        Assert.Equal("button", Line(lines, "LDG SHIFT button, grey").Kind);
    }

    // Two columns, each heading over its value, read as rows until 2026-12-24 ("ACTIVE DATABASE SECOND DATABASE, white").
    [Fact]
    public void The_status_tab_reads_its_databases()
    {
        var lines = Lines("v2_nd_tab_status").Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "SWAP button", "ACTIVE DATABASE: 24DEC-21JAN, green", "SECOND DATABASE: 26NOV-24DEC, green", "AIRPORT DATABASE: 24DEC-21JAN, green", "Functions button" },
            lines.SkipWhile(l => l != "SWAP button").Take(5));
    }

    [Fact]
    public void What_the_nd_shows_follows_its_controls_and_is_no_control_again()
    {
        var lines = Lines("v2_nd_cpt_arc_anf_1");
        var shown = lines.Where(l => l.Kind == "text").Select(l => l.Spoken).ToList();
        Assert.Contains("Airport: FINKENWERDER EDHI XFW", shown);
        Assert.Contains("NAV ACCUR DOWNGRADED, amber", shown);
        Assert.DoesNotContain(shown, l => l.Contains("ADD CROSS", StringComparison.Ordinal) || l.Contains("ARPT SEL", StringComparison.Ordinal));
        Assert.True(lines.ToList().FindIndex(l => l.Kind == "tab") < lines.ToList().FindIndex(l => l.Spoken.StartsWith("Airport:", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_landing_lines_runway_state_is_no_place_on_the_map()
    {
        // With an autobrake armed the line stands at half pixels ("WET-5" at 372.5): never "WET-5, green: 12 o'clock, 47 NM".
        foreach (string fixture in new[] { "v2_pfd_cpt_flight2_approach_flaps1", "v2_pfd_cpt_flight2_mach_selected", "v2_pfd_cpt_flight2_final_gs_loc" })
        {
            var lines = A350NdPage.Read(Nd(fixture)).Select(l => l.Spoken).ToList();
            Assert.Contains(lines, l => l.StartsWith("LDG 06R", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("WET-5", StringComparison.Ordinal));
        }
    }

    // A name off the screen (runway 05's ident behind the panel at the 0.5 NM zoom) reads with no click: the map moves first.
    [Fact]
    public void The_maps_names_read_where_they_lie_and_can_be_clicked()
    {
        var lines = Lines("v2_nd_cpt_arc_anf_0_5");
        var k = Line(lines, "Taxiway K, yellow: 10 o'clock, 345 m");
        Assert.Equal("map", k.Kind);
        Assert.InRange(k.ClickX, 215, 240);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "Runway 05, white: 6 o'clock, 1.2 km, off the screen");
    }

    [Fact]
    public void A_rose_map_scales_its_half_range_mark()
    {
        // The same stand at the same zoom as the ARC map: the mark says 0.1 where ARC's says 0.2.
        Assert.Contains(Lines("v2_nd_cpt_rose_zoom_0_2"), l => l.Spoken == "Stand F5, cyan: 1 o'clock, 185 m");
        Assert.Contains(Lines("v2_nd_cpt_rose_zoom_0_2"), l => l.Spoken.StartsWith("Map range: 0.1 NM", StringComparison.Ordinal));
        Assert.Contains(Lines("v2_nd_cpt_anf_marks"), l => l.Spoken == "Stand F5, cyan: 1 o'clock, 185 m");
    }

    [Fact]
    public void A_plan_map_reads_from_its_centre_north_up()
    {
        var lines = Lines("v2_nd_cpt_plan_zoom_airport");
        Assert.Contains(lines, l => l.Spoken.StartsWith("Map range: 0.1 NM", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken.Contains("from the map's center", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Spoken is "N, white" or "S, white" or "W E, white");
    }

    [Fact]
    public void A_dropdown_field_also_offers_its_arrow()
    {
        // A click in the box starts typing; the list opens from the arrow beside it (live: OMDB's runways on the RWY filter).
        var arrow = Line(Lines("v2_nd_cpt_arc_anf_1"), "Map item list button");
        Assert.InRange(arrow.ClickX, 172, 201);   // right of the text box, inside the dropdown's box
        Assert.InRange(arrow.ClickY, 820, 855);
    }

    [Fact]
    public void An_open_list_comes_first_and_its_items_are_clicked()
    {
        var lines = Lines("v2_nd_cpt_anf_item_list");
        Assert.Equal("menu", lines[0].Kind);
        Assert.Equal(new[] { "12L", "12R", "30L", "30R" }, lines.Where(l => l.Kind == "menu").Select(l => l.Spoken));
    }

    [Fact]
    public void A_dialog_says_what_it_asks_before_its_buttons()
    {
        var lines = Lines("v2_nd_cpt_anf_erase_dialog");
        Assert.Equal("ERASE ALL CROSSES, white", lines[0].Spoken);
        Assert.Equal("CANCEL button", lines[1].Spoken);
        Assert.Equal("CONFIRM button", lines[2].Spoken);
    }

    [Fact]
    public void The_marks_on_the_map_read_where_they_lie_and_are_clicked()
    {
        var lines = Lines("v2_nd_cpt_anf_marks");
        var flag = Assert.Single(lines, l => l.Spoken == "Flag on stand F5: 1 o'clock, 185 m");
        var cross = Assert.Single(lines, l => l.Spoken == "Cross on stand B3: 3 o'clock, 150 m");
        Assert.Equal("map", flag.Kind);
        Assert.Equal("map", cross.Kind);
    }

    // PLAN at the zoom with the panel open (v2_nd_cpt_plan_zoom_airport): the letters are a scale, and the map's centre is between N and S.
    [Fact]
    public void A_plan_map_with_the_panel_open_reads_about_its_centre()
    {
        var nd = Nd("v2_nd_cpt_plan_zoom_airport");
        var frame = A350NdMap.FrameOf(nd.Texts);
        Assert.NotNull(frame);
        Assert.True(frame!.Value.NorthUp);
        var n = nd.Texts.Single(t => A350NdMap.IsPlanLetter(t) && t.Text.Trim() == "N");
        var s = nd.Texts.Single(t => A350NdMap.IsPlanLetter(t) && t.Text.Trim() == "S");
        Assert.Equal((n.Y + s.Y) / 2, frame.Value.Y);
    }

    // OTHH arrival, 2.0.0 (2026-12-24): the status display of an ND with its function panel open read "MAP DATA LANDING ARPT SEL STATUS,
    // white", "M, grey" and "Vertical display: FROM THRESHOLD, white". The panel's texts read as the window reads them, after the ND's.
    [Theory]
    [InlineData("v2_nd_box_landing_tab", "LANDING tab, selected", "LDG PERF CODE: WET-5, cyan", "BTV EXIT AT: 2637 M FROM THRESHOLD, cyan")]
    [InlineData("v2_nd_box_map_data_tab", "MAP DATA tab, selected", "Map item: none, cyan", "ADD CROSS button, grey")]
    public void The_status_display_reads_an_open_function_panel_as_the_window_does(string fixture, params string[] expected)
    {
        var panel = A350NdPage.Panel(Nd(fixture));
        var window = Lines(fixture).Select(l => l.Spoken).ToList();
        Assert.All(expected, l => Assert.Contains(l, panel));
        Assert.All(panel, l => Assert.Contains(l, window));
        Assert.DoesNotContain(panel, l => l.StartsWith("Vertical display", StringComparison.Ordinal) || l.StartsWith("MAP DATA LANDING", StringComparison.Ordinal));
        Assert.Equal("Ground speed: 416, green", panel[0]);
        Assert.DoesNotContain(A350NdPage.FunctionButton, panel);
        Assert.DoesNotContain(panel, l => l.StartsWith("Taxiway M5", StringComparison.Ordinal));   // the map's names one by one: the window's
    }

    [Fact]
    public void With_the_function_panel_closed_the_status_display_reads_as_before() =>
        Assert.Equal(A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_arc_10")), A350NdPage.Panel(Nd("v2_nd_cpt_arc_10")));

    // The same capture: "END" among OTHH's taxiways is the exit line that ends with the runway ([A350-23]: measured at EDDB as BTV's last
    // exit), drawn as a taxiway's name is.
    [Fact]
    public void The_runways_end_is_no_taxiway_but_still_an_exit()
    {
        var shown = Lines("v2_nd_box_landing_tab").Select(l => l.Spoken).ToList();
        Assert.Contains(shown, l => l.StartsWith("Runway end, yellow: north, ", StringComparison.Ordinal) && l.Contains("on runway 34L, about ", StringComparison.Ordinal));
        Assert.Contains("Runway end: END, yellow", shown);
        Assert.DoesNotContain(shown, l => l.StartsWith("Taxiway", StringComparison.Ordinal) && l.Contains("END", StringComparison.Ordinal));
        Assert.Contains(MSFSBlindAssist.Aircraft.A350.A350BtvArming.ExitsOf(Nd("v2_nd_box_landing_tab")).Exits, e => e.Name == A350LandingExits.RunwayEnd);
    }

    // ---- BTV on the airport map ----

    // Live 2026-10-30, M9 set as OMDB 12L's exit on a wet runway: "RWY 12L - 3900 M - WET-5", "EXIT M9 2087 M", "ROT 63''",
    // "TURNAROUND 152'/169'" (the brakes' cooling after MAX and after IDLE reverse) at the ND's top left.
    [Fact]
    public void The_btv_block_reads_by_name()
    {
        var shown = Lines("v2_nd_btv_set").Where(l => l.Kind == "text").Select(l => l.Spoken).ToList();
        Assert.Contains("Landing runway: 34L, 4250 M, WET-5, green", shown);
        Assert.Contains("BTV exit: M10, 2636 M, green", shown);
        Assert.Contains("Runway occupancy: 81 seconds, green", shown);
        Assert.Contains("Turnaround: 107 minutes with max reverse, 128 minutes with idle reverse, green", shown);
        Assert.DoesNotContain(shown, l => l.StartsWith("Wind: 34L", StringComparison.Ordinal));   // the wind's place, when it is drawn
    }

    // Live 2026-10-30: the BTV exit's name on the runway turns cyan, the stands' colour, and it read among the buildings.
    [Fact]
    public void The_btv_exit_is_a_taxiway_never_a_building()
    {
        var shown = Lines("v2_nd_btv_set").Where(l => l.Kind == "text").Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(shown, l => l.StartsWith("Stands and buildings:", StringComparison.Ordinal) && l.Contains("M10", StringComparison.Ordinal));
        Assert.Contains(shown, l => l.StartsWith("Taxiways:", StringComparison.Ordinal) && l.Contains("M10", StringComparison.Ordinal));
    }

    [Fact]
    public void An_exit_too_short_says_so()
    {
        Assert.Equal("BTV exit: M6, 1500 M, TOO SHORT, orange", A350GroundDisplays.BtvRow("EXIT", new[] { "EXIT", "M6", "1500", "M", "TOO", "SHORT" }, "orange"));
    }

    [Fact]
    public void A_distance_entered_by_hand_reads_as_the_exit()
    {
        Assert.Equal("BTV exit: 2949 M, green", A350GroundDisplays.BtvRow("EXIT", new[] { "EXIT", "2949", "M" }, "green"));
    }

    // Live 2026-10-30: a taxiway's name is drawn several times along it, and only the one on the runway is the exit's: a click
    // there says SET BTV EXIT, or once set UNSET BTV EXIT, and that one turns cyan. Elsewhere the same click says neither.
    [Fact]
    public void The_exit_on_the_runway_is_the_drawing_a_click_lands_on()
    {
        var m10 = Assert.Single(Lines("v2_nd_btv_set"), l => l.Kind == "map" && l.Spoken.StartsWith("Taxiway M10", StringComparison.Ordinal));
        Assert.StartsWith("Taxiway M10 (BTV exit), cyan:", m10.Spoken);
        Assert.Contains("on runway 34L, about 2740 m from its threshold", m10.Spoken);
        var l9 = Assert.Single(Lines("v2_nd_btv_set"), l => l.Kind == "map" && l.Spoken.StartsWith("Taxiway L9", StringComparison.Ordinal));
        Assert.DoesNotContain("(BTV exit)", l9.Spoken);
        Assert.Equal("SET BTV EXIT", Lines("v2_nd_btv_exit_menu")[0].Spoken);
    }

    // TJSJ, 2.0.0 (2026-12-22): runway 10 set as the landing runway, its row at the ND's top left.
    [Fact]
    public void The_landing_runway_says_so()
    {
        var lines = Lines("v2_nd_cpt_plan_zoom_landing_tab_10");
        Assert.Contains(lines, l => l.Spoken.StartsWith("Runway 10 (landing), cyan:", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Spoken == "Landing runway: 10, 2440 M, DRY-6, green");
        Assert.Contains(lines, l => l.Spoken == "FOR BTV:SELECT EXIT, white");
    }

    // TJSJ, 2.0.0 (2026-12-22, parked): 1759 typed into BTV EXIT AT. The aircraft draws the row "EXIT 1759 M" over its prompt "FOR
    // BTV:SELECT EXIT" (drawn first, at the row's own place), on a black backing shorter than the prompt, so only the prompt's tail
    // stays on the screen beside the row. The two read as one row ("BTV exit: FOR, BTV:SELECT EXIT, 1759 M"). The owner the same day
    // ("Yes, leave it out"): the row reads alone, and the prompt under it is not read.
    [Fact]
    public void An_exit_row_drawn_over_its_prompt_reads_alone()
    {
        var shown = Lines("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759").Select(l => l.Spoken).ToList();
        Assert.Contains("Landing runway: 10, 2440 M, DRY-6, green", shown);
        Assert.Contains("BTV exit: 1759 M, green", shown);
        Assert.DoesNotContain(shown, l => l.Contains("SELECT EXIT", StringComparison.Ordinal));
        // The block's other two rows, as the aircraft draws them on the ground: no figure yet.
        Assert.Contains("Runway occupancy: 0 seconds, green", shown);
        Assert.Contains("Turnaround: 0 minutes with max reverse, 0 minutes with idle reverse, green", shown);
    }

    // OTHH 34L set as the landing runway (2026-12-24), the exit 2637 m from its threshold: M9 before it, M10 past it; A9 is another runway's.
    [Fact]
    public void A_taxiway_near_the_landing_runway_says_how_far_along_it_is()
    {
        var lines = Lines("v2_nd_box_landing_tab");
        string Of(string name) => Assert.Single(lines, l => l.Kind == "map" && l.Spoken.StartsWith($"Taxiway {name},", StringComparison.Ordinal)).Spoken;
        Assert.Contains("on runway 34L, about 2550 m from its threshold", Of("M9"));
        Assert.Contains("on runway 34L, about 2680 m from its threshold", Of("M10"));
        Assert.DoesNotContain("on runway", Of("A9"));
    }

    [Fact]
    public void The_airport_tabs_fms_airports_say_which_they_are()
    {
        var lines = Lines("v2_nd_arpt_fms");
        Assert.Contains(lines, l => l.Spoken == "Origin OMDB button, grey");
        Assert.Contains(lines, l => l.Spoken == "Destination OTHH button");
        Assert.Contains(lines, l => l.Spoken == "Alternate OEDF button");
        Assert.Contains(lines, l => l.Spoken == "ICAO, selected");
    }

    // The runway set to ICE-1 with L6 the exit: the landing needs 2769 m, the exit lies at 1798 (live 2026-12-25).
    [Fact]
    public void An_exit_the_runways_condition_makes_too_short_says_so()
    {
        var lines = Lines("v2_nd_btv_ice").Select(l => l.Spoken).ToList();
        Assert.Contains("Landing runway: 34L, 4250 M, ICE-1, green", lines);
        Assert.Contains("BTV exit: L6, 1798 M, TOO SHORT, amber", lines);
        Assert.Contains("RWY: 34L 4250 M, green; ROW LDG DIST: 2769 M, green", lines);
        Assert.Contains(lines, l => l.StartsWith("Taxiway L6 (BTV exit), cyan:", StringComparison.Ordinal));
        Assert.Equal("UNSET BTV EXIT", Lines("v2_nd_btv_unset_menu")[0].Spoken);
    }

    // The same map with the function panel open: a name under the messages' boxes is not on the screen, and a click there opens nothing
    // (live). One behind them is still the map's.
    [Fact]
    public void A_name_under_the_messages_is_off_the_screen()
    {
        var lines = Lines("v2_nd_btv_set");
        var m4 = Assert.Single(lines, l => l.Spoken.StartsWith("Taxiway M4,", StringComparison.Ordinal));
        Assert.EndsWith(", off the screen", m4.Spoken);
        Assert.Equal(-1, m4.ClickX);
        Assert.True(Assert.Single(lines, l => l.Spoken.StartsWith("Taxiway M5,", StringComparison.Ordinal)).ClickX > 0);
        Assert.True(Assert.Single(Lines("v2_nd_cross_flag"), l => l.Spoken.StartsWith("Taxiway U,", StringComparison.Ordinal)).ClickX > 0);
    }

    // LDG PERF CODE's list after five presses of the KCCU's down arrow (2026-12-25): its last four of six, the cyan box round the last.
    [Fact]
    public void The_open_lists_box_is_on_the_entry_the_arrows_reached()
    {
        var lines = Lines("v2_nd_perfcode_list");
        Assert.Equal(new[] { "COMP SNOW-4", "SNOW/SLIP-3", "WATER/SLUSH-2", "ICE-1" }, lines.Take(4).Select(l => l.Spoken));
        Assert.Equal(3, A350NdPage.HighlightedOf(lines));
        Assert.Null(A350NdPage.HighlightedOf(Lines("v2_nd_btv_set")));
    }

    // OMDB's stand, 2026-12-25: OTHH pressed in ARC answers with SET PLAN MODE alone; in PLAN its map loads for a minute and a half, every
    // choice of the panel grey meanwhile, and then its name is drawn.
    [Fact]
    public void A_press_that_brings_only_a_message_is_answered_by_it()
    {
        Assert.Equal(new[] { "SET PLAN MODE, cyan" }, A350NdPage.NewMessages(Lines("v2_nd_arpt_fms"), Lines("v2_nd_arpt_setplan")));
        Assert.Contains("ARPT MAP LOADING, white", A350NdPage.NewMessages(Lines("v2_nd_arpt_setplan"), Lines("v2_nd_arpt_loading")));
        Assert.Empty(A350NdPage.NewMessages(Lines("v2_nd_arpt_fms"), Lines("v2_nd_arpt_fms")));
        Assert.Equal(new[] { "BTV exit: M10, 2636 M, green" }, A350NdPage.NewMessages(Lines("v2_nd_btv_exit_menu"), Lines("v2_nd_btv_set")));
        Assert.Equal("Airport: HAMAD INTL OTHH DOH", A350NdPage.MapLoaded(Lines("v2_nd_arpt_loading"), Lines("v2_nd_btv_set")));
        Assert.Null(A350NdPage.MapLoaded(Lines("v2_nd_arpt_fms"), Lines("v2_nd_btv_set")));
        var loading = Lines("v2_nd_arpt_loading").Select(l => l.Spoken).ToList();
        Assert.Contains("ICAO, selected, grey", loading);
        Assert.Contains("IATA, grey", loading);
    }

    // ---- Range maps ----

    [Fact]
    public void The_radar_mode_is_no_name_on_the_map()
    {
        var lines = Lines("v2_nd_cpt_arc_20_wx");
        Assert.DoesNotContain(lines, l => l.Kind == "map" && l.Spoken.StartsWith("WX+T", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "Radar mode: WX+T, green");
    }

    // A bearing pointer's block and ROSE VOR's receiver block are no names on the map.
    [Theory]
    [InlineData("v2_nd_cpt_arc_20_vor1_pointer")]
    [InlineData("v2_nd_cpt_arc_20_vor2_pointer")]
    [InlineData("v2_nd_cpt_vor_10")]
    [InlineData("v2_nd_cpt_ls_10")]
    public void The_receivers_blocks_are_no_names_on_the_map(string fixture)
    {
        Assert.DoesNotContain(Lines(fixture), l => l.Kind == "map" && (l.Spoken.StartsWith("VOR", StringComparison.Ordinal) || l.Spoken.StartsWith("ILS", StringComparison.Ordinal)
            || l.Spoken.StartsWith("CRS", StringComparison.Ordinal) || l.Spoken.StartsWith("NM", StringComparison.Ordinal)));
    }

    // Live 2026-10-30, FL300: POSITION/TIME's marker on the path: "(20:45)" in green. It has no letters, so it read as a bare line with no place.
    [Fact(Skip = NeedsRoute)]
    public void A_time_marker_is_on_the_map_where_it_lies()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_cruise_time_marker"), mode: 3, range: 8);
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken.StartsWith("Time marker 20:45, green: 12 o'clock, ", StringComparison.Ordinal));
    }

    // Live 2026-10-30: the aircraft symbol's DIR TO opens a panel on the map whose ERASE and INSERT are DualTextButtons, read only as rows of
    // text ("ERASE INSERT", "* *", "TMPY TMPY"), so nothing in the window could press them.
    [Fact]
    public void The_direct_to_panels_erase_and_insert_are_buttons()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_fo_dirto_panel"), mode: 3, range: 7);
        var erase = Assert.Single(lines, l => l.Kind == "button" && l.Spoken == "ERASE * TMPY button, amber");
        Assert.Equal((265f, 647f), (erase.ClickX, erase.ClickY));
        var insert = Assert.Single(lines, l => l.Kind == "button" && l.Spoken == "INSERT * TMPY button, amber");
        Assert.Equal((542f, 647f), (insert.ClickX, insert.ClickY));
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("ERASE INSERT", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Spoken == "DIRECT, selected, yellow");
    }

    // Live at Dubai, 2026-12-25, each choice pressed: the waypoint's box read "Field: DB587" with its name on another line, no option said it was
    // the chosen one, the course's box read "Field: 244 d", and the runway of both plans "OMDB OMDB 30R 30R".
    [Theory]
    [InlineData("panel", "DIRECT TO: DB587, yellow|DIRECT TO list button|DIRECT, selected, yellow|DIRECT WITH ABEAM|CRS IN|CRS OUT")]
    [InlineData("abeam", "DIRECT TO: DB587, yellow|DIRECT TO list button|DIRECT|DIRECT WITH ABEAM, selected, yellow|CRS IN|CRS OUT")]
    [InlineData("crsin", "DIRECT TO: DB587, yellow|DIRECT TO list button|DIRECT|DIRECT WITH ABEAM|CRS IN, selected, yellow|CRS IN: 244°, yellow|CRS OUT")]
    [InlineData("crsout", "DIRECT TO: DB587, yellow|DIRECT TO list button|DIRECT|DIRECT WITH ABEAM|CRS IN|CRS OUT, selected, yellow|CRS OUT: 244°, cyan")]
    public void The_direct_to_panel_reads_its_waypoint_and_the_choice_made(string choice, string expected)
    {
        var lines = A350NdPage.Read(Nd("v2_nd_fo_dirto_" + choice), mode: 3, range: 7).Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "ERASE * TMPY button, amber", "INSERT * TMPY button, amber" }.Concat(expected.Split('|')), lines.Take(2 + expected.Split('|').Length));
        Assert.DoesNotContain(lines, l => l.StartsWith("DIRECT TO, white", StringComparison.Ordinal));
        Assert.Contains("OMDB 30R, white: 12 o'clock, 1.8 NM", lines);
    }

    // At an airport map's zoom the aircraft draws it over the function panel, both to be seen at once.
    [Fact]
    public void The_direct_to_panel_over_the_function_panel_reads_first_and_apart()
    {
        var lines = Lines("v2_nd_fo_dirto_over_map").Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "ERASE * TMPY button, amber", "INSERT * TMPY button, amber", "DIRECT TO: DB587, yellow", "DIRECT TO list button", "DIRECT", "DIRECT WITH ABEAM",
            "CRS IN", "CRS OUT, selected, yellow", "CRS OUT: 244°, cyan", "MAP DATA tab, selected", "LANDING tab", "ARPT SEL tab", "STATUS tab", "Map item: none, cyan" }, lines.Take(14));
    }

    [Fact]
    public void The_direct_to_panels_list_is_no_points_menu()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_fo_dirto_list"), mode: 3, range: 7).Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "DB587", "DB410", "LOPAP", "NABIX", "MOBUL", "ERASE * TMPY button, amber" }, lines.Take(6));
        Assert.DoesNotContain("Menu of DB410, green", lines);   // the map's own name behind it, never the list's title
    }

    // Review 3 (M4): a waypoint's menu opens with its title line first, so the selection stayed on an unrelated line; an erase dialog's
    // question has no menu line at all.
    [Fact]
    public void A_menu_or_dialog_just_opened_takes_the_selection()
    {
        MfdLine Line(string kind, string said) => new(kind, said, 1, 1);
        var map = new[] { Line("text", "Ground speed: 0, green"), Line("map", "Taxiway M9: east, 480 m") };
        var menu = new[] { Line("text", "Menu of DB407, green"), Line("menu", "FROM P.POS DIR TO"), Line("menu", "DELETE") };
        Assert.Equal(0, A350NdPage.SelectionFor(map, menu));   // its name first: DIR TO and DELETE take that point
        Assert.Null(A350NdPage.SelectionFor(menu, menu));   // already open: the pilot's place stands
        Assert.Null(A350NdPage.SelectionFor(menu, map));
        var dialog = new[] { Line("text", "ERASE ALL CROSSES?"), Line("button", "CANCEL button"), Line("button", "ERASE button") };
        Assert.Equal(0, A350NdPage.SelectionFor(map, dialog));
        Assert.Null(A350NdPage.SelectionFor(dialog, dialog));
    }

    // Live at Dubai, 2026-12-25: ERASE ALL CROSSES asked its question and the same click opened the runway's menu over it, as in the cockpit.
    // With that menu closed the selection had stayed at its row number, on "ARPT SEL tab".
    [Fact]
    public void A_question_under_a_menu_takes_the_selection_once_the_menu_is_closed()
    {
        var both = Lines("v2_nd_cpt_anf_erase_under_menu");
        var question = Lines("v2_nd_cpt_anf_erase_dialog");
        Assert.Equal(new[] { "Menu of OMDB30R, green", "FROM P.POS DIR TO *", "INSERT NEXT WPT", "DELETE *", "DATA", "ERASE ALL CROSSES, white", "CANCEL button", "CONFIRM button" },
            both.Take(8).Select(l => l.Spoken));
        Assert.Equal(0, A350NdPage.SelectionFor(both, question, 4));
        Assert.Null(A350NdPage.SelectionFor(question, question, 2));
    }

    [Fact]
    public void On_the_rose_every_name_seen_in_the_cockpit_is_read()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_navaid_min_rose"), mode: 2, range: 8).Select(l => l.Spoken).ToList();
        foreach (var name in new[] { "OMDB 30R, white", "DB570, green", "DB586, green", "DB587, green", "DB410, green", "LOPAP, green", "NABIX, green", "MOBUL, green", "VEGEK, green", "Navaid MIN, cyan" })
            Assert.Single(lines, l => l.StartsWith(name + ":", StringComparison.Ordinal));
    }

    // Behind the vertical display, and behind the DIR TO panel in its place, the cockpit shows no names of the map.
    [Theory]
    [InlineData("v2_nd_fo_dirto_panel", "DB410|LOPAP|NABIX|Navaid MIN")]
    [InlineData("v2_nd_arc_wpt_menu", "DB410|LOPAP|NABIX|Navaid MIN")]
    public void A_name_drawn_over_is_not_read(string fixture, string names)
    {
        var nd = Nd(fixture);
        foreach (var name in names.Split('|'))
        {
            Assert.Contains(nd.Texts, t => t.Text.Trim() == name.Split(' ')[^1]);
            Assert.DoesNotContain(A350NdPage.Read(nd, mode: 3, range: 7), l => l.Spoken.StartsWith(name, StringComparison.Ordinal));
        }
    }

    // The plan's runway on a range map: it is no taxiway, and it says where it lies, once, as the map's other names do.
    [Fact]
    public void A_range_map_says_where_the_plans_runway_is()
    {
        var lines = Lines("v2_unit_inner_left_flight1_170");
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("Taxiway", StringComparison.Ordinal));
        var runway = Assert.Single(lines, l => l.Kind == "map" && l.Spoken.StartsWith("OTHH 34L, white: ", StringComparison.Ordinal));
        Assert.Contains("12 o'clock, 12 NM", runway.Spoken);   // beside the navaid DOH, at the field
    }

    // On a range map a name can be clicked and says where it lies: ALF, the stand's navaid, 8 NM out at 1 o'clock on ARC at 10, 20 and
    // 320 NM (its label stands beside its symbol: the nearer it is drawn to the aircraft, the more the label's offset weighs). Fix round
    // 1's one scale (240.4 px for half the range, where 1.2.8's ARC took 482 for the whole) moves ARC 20's 8.24 NM to 8.26: 8.3.
    [Theory]
    [InlineData("v2_nd_cpt_arc_10", "Navaid ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_arc_20", "Navaid ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_fo_arc_20", "Navaid ALF, cyan: 1 o'clock, 8.3 NM")]
    public void On_a_range_the_names_on_the_map_can_be_clicked_and_say_where_they_lie(string fixture, string said)
    {
        var alf = Line(Lines(fixture), said);
        Assert.Equal("map", alf.Kind);
        Assert.DoesNotContain(Lines(fixture), l => l.Kind == "text" && l.Spoken.EndsWith("ALF, cyan", StringComparison.Ordinal));
    }

    // The cruise at FL220, ARC 40 NM: TOSNA ahead (4.8 NM by its TO block), LABEX 21 NM by the vertical display.
    [Fact]
    public void On_a_range_the_routes_names_can_be_clicked_and_say_where_they_lie()
    {
        var lines = Lines("v2_pfd_cpt_doh_cruise_std");
        var labex = Line(lines, "LABEX, green: 1 o'clock, 20 NM");
        Assert.Equal("map", labex.Kind);
        Assert.InRange(labex.ClickX, 500, 520);
        Assert.InRange(labex.ClickY, 396, 416);
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken == "TOSNA, white: 12 o'clock, 4.4 NM");
    }

    [Fact]
    public void The_aircraft_symbol_is_a_line_on_a_range_map()
    {
        var arc = Line(Lines("v2_nd_cpt_arc_320"), A350NdPage.AircraftSymbol);
        Assert.Equal((404f, 629f), (arc.ClickX, arc.ClickY));
        var rose = Line(Lines("v2_nd_cpt_nav_10"), A350NdPage.AircraftSymbol);
        Assert.Equal((404f, 379f), (rose.ClickX, rose.ClickY));   // the range rings' centre on 2.0.0 (their strokes, v2_nd_cpt_plan_10)
        Assert.DoesNotContain(Lines("v2_nd_cpt_plan_10"), l => l.Spoken == A350NdPage.AircraftSymbol);
    }

    // PLAN 40 NM in the cruise, centred on the TO waypoint PUTIB: the route west to LABEX.
    [Fact]
    public void A_plan_map_says_where_a_name_lies_from_its_centre()
    {
        var lines = Lines("v2_nd_cpt_doh_plan_40");
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken == "LABEX, green: west, 30 NM from the map's center");
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken == "RORON, green: east, 11 NM from the map's center");
    }

    // 1.2.8 took the range from the side's knob, and a name read with no place without it. On 2.0.0 the ND says its own range: the knobs
    // are not needed for a place.
    [Fact]
    public void Without_the_knobs_a_name_still_reads_where_it_lies()
    {
        Assert.Contains(A350NdPage.Read(Nd("v2_nd_cpt_arc_10"), mode: null, range: null), l => l.Kind == "map" && l.Spoken == "Navaid ALF, cyan: 1 o'clock, 8.3 NM");
    }

    [Theory]
    [InlineData("v2_nd_cpt_arc_320")]
    [InlineData("v2_pfd_cpt_aligning")]
    [InlineData("v2_pfd_cpt_flight_alt_star_2000")]
    public void Flags_and_readouts_are_no_names_on_the_map(string fixture)
    {
        var map = Lines(fixture).Where(l => l.Kind == "map").Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(map, l => l.StartsWith("WXR", StringComparison.Ordinal) || l.StartsWith("TCAS", StringComparison.Ordinal) || l.StartsWith("NAV ACCUR", StringComparison.Ordinal)
            || l.StartsWith("TERR", StringComparison.Ordinal) || l.StartsWith("TA ONLY", StringComparison.Ordinal) || l.StartsWith("MAP NOT AVAIL", StringComparison.Ordinal));
    }

    [Fact]
    public void A_waypoints_menu_reads_its_title_first()
    {
        var lines = Lines("v2_nd_wpt_menu");
        Assert.Equal("Menu of OMDB30R, green", lines[0].Spoken);
        Assert.Equal("FROM P.POS DIR TO *", lines[1].Spoken);
        Assert.Equal("INSERT NEXT WPT", lines[2].Spoken);
        Assert.Equal("DELETE *", lines[3].Spoken);
    }

    [Fact]
    public void The_first_officers_nd_reads_on_its_own_screen()
    {
        var lines = Lines("v2_nd_fo_arc_20");
        Assert.Contains(lines, l => l.Spoken == "Range rings: 10, 15, cyan");
        Assert.Contains(lines, l => l.Spoken == A350NdPage.AircraftSymbol && l.ClickX == 404f && l.ClickY == 629f);
    }

    // ---- The flight path's symbols, read by their sprites ----

    // The flight to OTHH (2026-12-24, 2.0.0, ARC): the flight path's symbols with no name of their own, in plain strokes and fills, each at its
    // place once.
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_041", "Level off in climb, cyan: ", "Speed change, magenta: ", "End of the vertical display's range, cyan: ")]
    [InlineData("v2_unit_inner_left_flight1_121", "End of the vertical display's range, cyan: 12 o'clock, ")]
    [InlineData("v2_unit_inner_left_flight1_159", "Top of descent, white: ", "Speed change, magenta: ")]
    [InlineData("v2_unit_inner_left_flight1_170", "Vertical display: Decelerate point, magenta: ", "Vertical display: Speed change, magenta: ")]
    public void The_path_symbols_read_with_their_place(string fixture, params string[] starts)
    {
        var lines = Lines(fixture).Select(l => l.Spoken).ToList();
        foreach (var start in starts)
        {
            Assert.Single(lines, l => l.StartsWith(start, StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l + ": " == start);   // said once, with its place
        }
    }

    // On the final descent: what the vertical display draws of the path, on its two scales, in the order of the distance.
    [Fact]
    public void The_vertical_display_places_the_paths_symbols()
    {
        var nd = A350GroundDisplays.ReadNd(Nd("v2_unit_inner_left_flight1_170"));
        Assert.Equal(new[]
        {
            "Vertical display: EGNUG, white: 6 NM, 8000 feet; between 8000 and 9000 feet, magenta",
            "Vertical display: MISOX, green: 11 NM, 6600 feet; at or above 6000 feet, magenta", "Vertical display: SIDMU, green: 14 NM, 5800 feet",
            "Vertical display: LOVAN, green: 17 NM, 4900 feet; at or above 4000 feet, magenta", "Vertical display: Speed change, magenta: 20 NM, 4100 feet",
            "Vertical display: constraint at or below 3500 feet, magenta: 22 NM",   // MUXED's, its name under the display's foot
            "Vertical display: Decelerate point, magenta: 23 NM, 3500 feet", "Vertical display: Flaps 1 point, white: 26 NM, 3500 feet",
        }, nd.Where(l => l.StartsWith("Vertical display: ", StringComparison.Ordinal)));
        Assert.DoesNotContain("D, magenta", nd);
    }

    // PLAN, centered on MUXED: Doha's arrival at the stand in Dubai (2026-12-25), the plan before the center left of it, with every limit of the
    // F-PLN page and the chart: EGNUG 8000 to 9000, MISOX 6000 or above, HH811 at 2500, and the flaps' points where that page has (FLAP1), (FLAP2).
    [Fact]
    public void On_plan_the_vertical_display_reads_the_arrival_round_the_maps_center()
    {
        var nd = Nd("v2_nd_plan40_dest");
        Assert.Equal(new[]
        {
            "Vertical display: NO TERR & WX DATA AVAIL, white",
            "Vertical display: BAYAN, green: 28 NM before the map's center, 13000 feet; at or above 13000 feet, white",
            "Vertical display: EGNUG, green: 16 NM before the map's center, 8900 feet; between 8000 and 9000 feet, white",
            "Vertical display: MISOX, green: 11 NM before the map's center, 7200 feet; at or above 6000 feet, white",
            "Vertical display: SIDMU, green: 8.2 NM before the map's center, 6300 feet",
            "Vertical display: LOVAN, green: 4.9 NM before the map's center, 5200 feet; at or above 4000 feet, white",
            "Vertical display: Decelerate point, magenta: 0.9 NM after the map's center, 3500 feet",
            "Vertical display: MUXED, green: at the map's center, 3500 feet; between 2500 and 3500 feet, white",
            "Vertical display: Flaps 1 point, white: 3.8 NM after the map's center, 3500 feet",
            "Vertical display: Flaps 2 point, white: 7.6 NM after the map's center, 3200 feet",
            "Vertical display: PASID, green: 7.2 NM after the map's center, 3300 feet; at or above 2500 feet, white",
            "Vertical display: HH811, green: 10 NM after the map's center, 2500 feet; at 2500 feet, white",
            "Vertical display: OTHH runway 34L, white: 18 NM after the map's center, 100 feet",
        }, A350GroundDisplays.ReadNd(nd).Where(l => l.StartsWith("Vertical display: ", StringComparison.Ordinal)));
        var window = A350NdPage.Read(nd, 4, 5);
        // The cross-track error stands at PLAN's own place: no name on the map.
        Assert.Contains(window, l => l.Spoken == "Cross track error: 0.5 NM left, green");
        Assert.DoesNotContain(window, l => l.Spoken.StartsWith("0.5L", StringComparison.Ordinal));
        Assert.Contains(window, l => l.Spoken.StartsWith("Flaps 2 point, white: west, 7.", StringComparison.Ordinal));
        Assert.Contains(A350NdPage.Read(Nd("v2_nd_plan320_gate"), 4, 8), l => l.Spoken == "Top of descent, white: west, 160 NM from the map's center");
    }

    // A temporary plan leaves the DIR TO panel's course box on the screen, the panel closed (OMDB, 2026-12-25).
    [Fact]
    public void The_dir_to_course_left_on_the_screen_says_what_it_is() =>
        Assert.Equal("DIR TO course: 244°, cyan", A350NdPage.Read(Nd("v2_nd_tmpy_route"), 3, 5).First().Spoken);

    // The ILS course's pointer on the compass's rim, ARC's and ROSE's, as the receiver's block gives it ("course 336"); the departure's
    // runway before it (30R at OMDB).
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_033", "LS course: 299, magenta")]
    [InlineData("v2_unit_inner_left_flight1_187", "LS course: 336, magenta")]
    [InlineData("v2_unit_inner_left_flight1_187", "Selected heading: 250, cyan")]
    public void The_compass_reads_its_pointers(string fixture, string said) =>
        Assert.Contains(said, A350GroundDisplays.ReadNd(Nd(fixture)));

    // Fix round 1: the selected heading always has its name. 2.0.0 draws the bug on ARC's compass as an untextured cyan stroke about 37 by 32
    // px, 509 px from the aircraft (v2_pfd_cpt_flight_hdg_mode: own 385 to 423, 104 to 136, on the lubber line); its degrees come from the
    // compass's own figures either side of it. Off the scale the selected heading is a cyan figure at the scale's end ("320" at 750,204 in
    // turn_right). The simulator's heading at each capture: 284.0 in hdg_mode, 240.0 in op_climb and level_10000, 318.3 in flaps_full,
    // each in HDG with the bug on the lubber line.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_hdg_mode", "Selected heading: 284, cyan")]
    [InlineData("v2_pfd_cpt_flight_op_climb", "Selected heading: 240, cyan")]
    [InlineData("v2_pfd_cpt_flight_level_10000", "Selected heading: 240, cyan")]
    [InlineData("v2_pfd_fo_flight_level_10000", "Selected heading: 240, cyan")]
    [InlineData("v2_pfd_cpt_flight_flaps_full", "Selected heading: 318, cyan")]
    [InlineData("v2_pfd_cpt_flight_turn_right", "Selected heading: 320, cyan")]
    [InlineData("v2_pfd_fo_flight_turn_right", "Selected heading: 320, cyan")]
    public void The_selected_heading_reads_with_its_name(string fixture, string said)
    {
        var nd = A350GroundDisplays.ReadNd(Nd(fixture));
        Assert.Single(nd, l => l.StartsWith("Selected heading", StringComparison.Ordinal));
        Assert.Contains(said, nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("320", StringComparison.Ordinal));   // never a bare figure
        Assert.Contains(said, Lines(fixture).Select(l => l.Spoken));
    }

    // The owner, 2026-12-20 (check 25): with the FCU in TRK/FPA (L:INI_TRACK_FPA_STATE, which the ND's draw cannot show) the same mark
    // reads "Selected track", by the bug (hdg_mode, trk_fpa) and by the off-scale figure (turn_right) alike; nothing else changes. In
    // HDG/VS, or with the FCU's selection unread, it stays "Selected heading".
    [Theory]
    [InlineData("v2_pfd_cpt_flight_hdg_mode", "Selected track: 284, cyan")]
    [InlineData("v2_pfd_cpt_flight_trk_fpa", null)]
    [InlineData("v2_pfd_cpt_flight_turn_right", "Selected track: 320, cyan")]
    public void The_selected_mark_reads_as_a_track_in_trk_fpa(string fixture, string? said)
    {
        var heading = A350GroundDisplays.ReadNd(Nd(fixture));
        var track = A350GroundDisplays.ReadNd(Nd(fixture), trackSelected: true);
        Assert.Single(heading, l => l.StartsWith("Selected heading: ", StringComparison.Ordinal));
        Assert.Equal(heading.Select(l => l.Replace("Selected heading: ", "Selected track: ", StringComparison.Ordinal)), track);
        if (said != null) Assert.Contains(said, track);
        var lines = A350NdPage.Read(Nd(fixture), trackSelected: true).Select(l => l.Spoken).ToList();
        Assert.Single(lines, l => l.StartsWith("Selected track: ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected heading", StringComparison.Ordinal));
        // The ND window shows what its page reads, with the FCU's selection it is given.
        Assert.Equal(lines, A350NdWindow.PageLines(Nd(fixture), dark: false, trackSelected: true).Shown);
        Assert.Contains(heading.Single(l => l.StartsWith("Selected heading: ", StringComparison.Ordinal)),
            A350NdWindow.PageLines(Nd(fixture), dark: false).Shown);
    }

    // Fix round 1: the Displays panels' ND (and its hotkey, both through ReadDisplay) read the mark as the ND window does, from the one
    // source, the definition's cached L:INI_TRACK_FPA_STATE; unread, or 0, it stays "Selected heading".
    [Theory]
    [InlineData(1.0, "Selected track: 284, cyan")]
    [InlineData(0.0, "Selected heading: 284, cyan")]
    [InlineData(null, "Selected heading: 284, cyan")]
    public void The_nd_panels_read_the_mark_from_the_fcus_trk_fpa(double? state, string said)
    {
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition();
        string key = def.KeyForInput("INI_TRACK_FPA_STATE");
        def.Cached = (_, k) => k == key ? state : null;
        def.Attach(new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero));
        foreach (string panel in new[] { "Captain ND", "First Officer ND" })
        {
            var lines = def.ReadDisplay(A350DarkTests.Panel(panel), Nd("v2_pfd_cpt_flight_hdg_mode"));
            Assert.Contains(said, lines);
        }
        Assert.Equal(state is >= 0.5, def.TrackSelected(new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero)));
    }

    // Nothing else matches: RWY TRK (level_8000, no heading selected) and every stand capture draw no bug and no figure.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_level_8000")]
    [InlineData("v2_pfd_fo_flight_level_8000")]
    [InlineData("v2_nd_cpt_arc_10")]
    [InlineData("v2_nd_cpt_arc_320")]
    [InlineData("v2_nd_cpt_nav_10")]
    [InlineData("v2_nd_cpt_plan_10")]
    [InlineData("v2_nd_cpt_ls_10")]
    [InlineData("v2_nd_fo_arc_20")]
    public void No_selected_heading_where_none_is_drawn(string fixture)
    {
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(Nd(fixture)), l => l.StartsWith("Selected heading", StringComparison.Ordinal));
    }

    // Off the left end the figure stands at local 30,210, the right end's mirror (240 selected in the descent to OTHH, 2026-12-25).
    [Fact]
    public void The_selected_heading_off_the_scales_left_end_reads()
    {
        var nd = Nd("v2_unit_inner_left_flight3_des_030");
        Assert.Contains("Selected heading: 240, cyan", A350GroundDisplays.ReadNd(nd));
        Assert.DoesNotContain("240, cyan", A350GroundDisplays.ReadNd(nd));
    }

    // The airport map without a name on it: drawn before they are (the change of range), or with the airport beyond the screen. Its title, its
    // range and the runway under the aircraft read by name all the same, and an airport far away has its distance.
    [Theory]
    [InlineData("des_039", "Airport: HAMAD INTL OTHH DOH", "Map range: 1 NM, cyan")]
    [InlineData("des_043", "Airport: HAMAD INTL OTHH DOH, 37 NM", "Map range: 2 NM, cyan")]
    [InlineData("app_043", "Airport: HAMAD INTL OTHH DOH", "Position: 16R-34L, yellow", "Map range: 2 NM, cyan", "LDG 34L WET-5 2201, green; M, cyan")]
    public void An_airport_map_with_no_name_on_it_reads_its_title_range_and_position(string recording, params string[] lines)
    {
        var page = A350NdPage.Read(Nd("v2_unit_inner_left_flight3_" + recording), mode: 3).Select(l => l.Spoken).ToList();
        Assert.All(lines, line => Assert.Contains(line, page));
        Assert.DoesNotContain(page, l => l is "1, cyan" or "2, cyan" or "37, green" or "NM, cyan" or "16R-34L, yellow" || l.EndsWith("OTHH DOH, white", StringComparison.Ordinal));
    }

    // The targets low on ARC, whose altitude or speed is drawn under the screen's foot: KAC675's "-71" at y 1025.7, FDB550's speed at 1036.
    // What is on the screen is said of the target, never as the vertical display's caption or a bare figure. Under the vertical display
    // nothing of it is on the screen (QTR829, 2026-12-26), so nothing is said.
    [Fact]
    public void A_target_half_below_the_screen_is_still_one_line()
    {
        A350DrawCapture descentNd = Nd("v2_unit_inner_left_flight3_emerdes_022"), climbNd = Nd("v2_unit_inner_left_flight3_to_054");
        var descent = A350NdPage.Read(Uncovered(descentNd), mode: 3).Select(l => l.Spoken).ToList();
        Assert.Contains("Traffic KAC675, its altitude off the screen, speed 229, white", descent);
        Assert.DoesNotContain("229, white", descent);
        var climb = A350NdPage.Read(Uncovered(climbNd), mode: 3).Select(l => l.Spoken).ToList();
        Assert.Contains(climb, l => l.StartsWith("Traffic FDB550, 1400 feet above", StringComparison.Ordinal) && !l.Contains("speed"));
        Assert.Contains("Traffic UAE41P, its altitude off the screen, speed 169, white", climb);
        Assert.DoesNotContain("169, white", climb);
        // The same from the display's own reader, which has no window beside it.
        Assert.Contains("Traffic KAC675, its altitude off the screen, speed 229, white", A350GroundDisplays.ReadNd(Uncovered(descentNd)));

        string[] covered = { "KAC675", "229, white", "FDB550", "UAE41P", "169, white" };
        foreach (var nd in new[] { descentNd, climbNd })
        {
            Assert.DoesNotContain(A350NdPage.Read(nd, mode: 3), l => covered.Any(l.Spoken.Contains));
            Assert.DoesNotContain(A350GroundDisplays.ReadNd(nd), l => covered.Any(l.Contains));
        }
        Assert.Contains("Vertical display: VIEW ALONG ACFT TRK, white", A350NdPage.Read(descentNd, mode: 3).Select(l => l.Spoken));
    }

    // "30000" pushed over the vertical display's top edge is cut away: no line of its own.
    [Fact]
    public void An_altitude_label_over_the_vertical_displays_edge_is_not_said()
    {
        var nd = Nd("v2_unit_inner_left_flight3_emerdes_006");
        Assert.Contains(nd.Texts, t => t.Text.Trim() == "30000" && t.Clipped);
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(nd), l => l.Contains("30000"));
    }

    // A message box's line and a map name at its height are two lines, and a plan point named by digits stands beside no airport.
    [Theory]
    [InlineData("v2_nd_time_marker", "TCAS STBY, white", "DB587, green")]
    [InlineData("v2_unit_inner_left_flight3_to_054", "Waypoint 460, green", "OMDB, white")]
    public void A_message_and_a_plan_point_stand_alone(string fixture, string first, string second)
    {
        var read = A350GroundDisplays.ReadNd(Nd(fixture));
        Assert.Contains(first, read);
        Assert.Contains(second, read);
    }

    // Fix round 2: the off-scale figure has a place of its own the display gives it, local 748,210 (both turn_right captures, captain's
    // and first officer's alike), drawn at 750.34,203.57 of the ND. The airport map's cyan stand numbers ("120", "121", "122" in
    // v2_nd_cpt_plan_zoom_airport) are drawn at local 0,0 wherever the map puts them: one landing where the figure stands is the map's.
    [Theory]
    [InlineData("v2_nd_cpt_plan_zoom_airport")]
    [InlineData("v2_nd_cpt_arc_anf_1")]
    public void A_map_label_where_the_off_scale_figure_stands_is_no_selected_heading(string fixture)
    {
        var nd = Nd(fixture);
        var stand = Nd("v2_nd_cpt_plan_zoom_airport").Texts.First(t => t.Text.Trim() == "121");
        Assert.Equal((0f, 0f), (stand.LocalX, stand.LocalY));
        var moved = nd with { Texts = nd.Texts.Append(stand with { X = 750.33954f, Y = 203.57214f }).ToList() };
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(moved), l => l.StartsWith("Selected heading", StringComparison.Ordinal));
        Assert.DoesNotContain(A350NdPage.Read(moved), l => l.Spoken.StartsWith("Selected heading", StringComparison.Ordinal));
    }

    // Every 2.0.0 capture with an ND, read from its raw texts here (not through the reader): a cyan three-figure text at local 748,210
    // or 30,210 is drawn only where the simulator's selected heading lay off the scale, the turn right of both sides (320 selected, 245
    // flown) and the descent to OTHH (240 selected, 337 flown).
    // The reader takes exactly those texts.
    [Fact]
    public void The_off_scale_figure_is_drawn_only_where_the_selected_heading_was_off_the_scale()
    {
        var found = new List<string>();
        int withNd = 0;
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal))
        {
            if (file!.StartsWith("v2_units_", StringComparison.Ordinal)) continue;   // arrays of captures, not one
            var nd = A350Fixtures.OwnOf(file, "ND");
            if (nd == null) continue;
            withNd++;
            var raw = nd.Texts.Where(t => t.ColourName == "cyan" && t.Text.Trim() is { Length: 3 } s && s.All(char.IsDigit)
                && (Math.Abs(t.LocalX - 748) < 0.5f || Math.Abs(t.LocalX - 30) < 0.5f) && Math.Abs(t.LocalY - 210) < 0.5f).ToList();
            if (raw.Count > 0)
            {
                found.Add(file);
                Assert.All(raw, t => Assert.True((Math.Abs(t.X - 750.34f) < 0.5f || Math.Abs(t.X - 27.7f) < 0.5f) && Math.Abs(t.Y - 203.57f) < 0.5f, $"{file}: {t}"));
            }
            Assert.Equal(raw, nd.Texts.Where(A350NdMap.IsSelectedHeadingFigure).ToList());
        }
        Assert.Equal(230, withNd);  // 229 before Rose LS on Vienna's ILS, 2026-12-28; 224 before the four of the satellite approach to OTHH 34R and the Mach target, 2026-12-27; 223 before the traffic behind the vertical display, 2026-12-26; 222 before the runway in the map's middle at OTHH, 2026-12-26; 219 before the three with failed sensors on the stand at Doha, 2026-12-25; 206 before thirteen of the second flight to OTHH, 2026-12-25; 166 before eight of the flight to OTHH with the PFD's drawn symbols, 2026-12-25; 146 before the seven of the flight to OTHH added on 2026-12-25, 140 before the five of the ND's menus at OMDB B1 on 2026-12-25, 138 before the two of the speed brake there, 124 before the fourteen kept with A350Capture, 2026-12-24; 115 before the nine of the flight to OTHH, 2026-12-24; 110 before the five of TJSJ, 2026-12-22 (v2_nd_cpt_plan_zoom_landing_tab_* and _map_menu*: the
                                    // airport map's LANDING tab and click menu); 109 before the owner's descent of 2026-12-21 (v2_pfd_cpt_descent_circled_1):
                                    // with the seven captain's units of the flight to EDDB (v2_pfd_cpt_flight2_*, plan v2-04 Task F1) and
                                    // its departure's plan point (v2_nd_cpt_departure_plan_point_1150, Task F3), then sequenced
                                    // (v2_nd_cpt_sequenced_plan_point_1150, Task F3b), and the three units at the EDDB 06R threshold
                                    // with LS on (v2_pfd_*_ils_threshold_*, Task F5), and the six at its far end
                                    // (v2_pfd_*_ils_far_end_*, Task F5 fix round 1), and the seven on its centerline
                                    // about the glideslope (v2_pfd_*_ils_rwy_*, fix round 2)
        Assert.Equal(new[] { "v2_pfd_cpt_flight_turn_right.json", "v2_pfd_fo_flight_turn_right.json", "v2_unit_inner_left_flight3_des_030.json" }, found);
    }

    // The bug across north: ARC's figures 34, 35, 0, 1, 2 (the figure is tens of degrees; north is "0") turned about the compass's
    // pivot (404,618, fitted to the figures of v2_nd_cpt_arc_10 and hdg_mode: radius 517) for a heading of 000, the bug turned about the
    // aircraft (404,629) to either side of north.
    [Theory]
    [InlineData(-4.0, "Selected heading: 356, cyan")]
    [InlineData(3.0, "Selected heading: 003, cyan")]
    [InlineData(-14.0, "Selected heading: 346, cyan")]
    public void The_selected_heading_reads_across_north(double offNorth, string said)
    {
        var capture = Nd("v2_pfd_cpt_flight_hdg_mode");
        var bug = capture.Shapes!.First(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "cyan"
            && s.X1 - s.X0 is >= 30 and <= 45 && s.Y1 - s.Y0 is >= 28 and <= 45);
        float w = bug.X1 - bug.X0, h = bug.Y1 - bug.Y0;
        double a = offNorth * Math.PI / 180;
        float bx = 404 + (float)(509 * Math.Sin(a)), by = 629 - (float)(509 * Math.Cos(a));
        var texts = new[] { 34, 35, 0, 1, 2 }.Select(tens =>
        {
            double t = (tens >= 18 ? tens * 10 - 360 : tens * 10) * Math.PI / 180;
            float x = 404 + (float)(-3 * Math.Cos(t) + 517 * Math.Sin(t)), y = 618 + (float)(-3 * Math.Sin(t) - 517 * Math.Cos(t));
            return new DrawnText(tens.ToString(System.Globalization.CultureInfo.InvariantCulture), x, y, -3, -517, 0, A350Rgba.Of("white"));
        }).ToList();
        var drawn = capture with { Texts = texts, Shapes = new[] { bug with { X0 = bx - w / 2, X1 = bx + w / 2, Y0 = by - h / 2, Y1 = by + h / 2 } } };
        Assert.Equal(said, A350NdMap.SelectedHeadingLine(drawn, texts));
    }
}
