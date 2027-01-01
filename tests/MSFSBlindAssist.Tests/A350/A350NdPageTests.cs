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

    private static MfdLine Line(IReadOnlyList<MfdLine> lines, string spoken) => lines.Single(l => l.Spoken == spoken);

    private const string NeedsTraffic = "needs a 2.0.0 capture: traffic on the ND (a target climbing, descending, with FLT ID on)";
    private const string NeedsLanding = "needs a 2.0.0 capture: the airport map with a landing runway and a BTV exit set";
    private const string NeedsRoute = "needs a 2.0.0 capture: a flight plan on a range map (its waypoints, the TO waypoint's block)";
    private const string NeedsSprites = "needs a 2.0.0 capture: the flight path's symbols and the flap points (a flight plan in the air)";

    // ---- Each mode, as drawn on the stand at EDHI (2.0.0, 10 NM) ----

    // Reviewed line by line against the captures (plan v2-04 Task 5): the corners, the receiver's block on ROSE LS and VOR, the range rings'
    // labels, the vertical display as a block of its own, the messages, the aircraft symbol where the mode puts it, and ALF where it lies.
    // Fix round 1: ROSE NAV's ALF is the map's navaid label, never a TO waypoint (no flight plan); PLAN's, above y 100, reads with its place.
    [Theory]
    [InlineData("v2_nd_cpt_ls_10", "Range rings: 2.5, 5, cyan|Receiver: ILS2, 108.10, course 046, magenta|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button")]
    [InlineData("v2_nd_cpt_vor_10", "Range rings: 2.5, 5, cyan|Receiver: VOR1, 0.00, course ---, ALF, cyan|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button")]
    [InlineData("v2_nd_cpt_nav_10", "Range rings: 2.5, 5, cyan|Vertical display range: 0 1.25 2.5 3.75 5, cyan|Vertical display altitudes: 1500 1000 500 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button|ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_arc_10", "Range rings: 5, 7.5, cyan|Vertical display range: 0 2.5 5 7.5 10, cyan|Vertical display altitudes: 3000 2000 1000 0, white|Vertical display: VIEW ALONG ACFT TRK, white|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|Aircraft symbol button|ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_plan_10", "Range rings: 2.5, 5, cyan|TA ONLY, white|NAV ACCUR DOWNGRADED, amber|ALF, cyan: north east, 8.3 NM from the map's center")]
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
        var alf = Assert.Single(Lines(fixture), l => l.Kind == "map" && l.Spoken.StartsWith("ALF, cyan: ", StringComparison.Ordinal));
        var place = System.Text.RegularExpressions.Regex.Match(alf.Spoken, @"^ALF, cyan: (.+), ([\d.]+) NM");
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
    [Fact(Skip = NeedsTraffic)]
    public void Traffic_says_how_far_above_and_where()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_traffic_rose"), mode: 2, range: 5).Select(l => l.Spoken).ToList();
        Assert.Contains(lines, l => l.StartsWith("Traffic 700 feet above, descending: 6 o'clock, 10", StringComparison.Ordinal) && l.EndsWith(", white", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("+07", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("+07", "700 feet above")]
    [InlineData("-13", "1300 feet below")]
    [InlineData("+00", "at the same level")]
    [InlineData("-00", "at the same level")]
    public void Traffic_altitude_in_words(string drawn, string said) => Assert.Equal(said, A350NdMap.TrafficAltitude(drawn));

    [Fact(Skip = NeedsTraffic)]
    public void The_status_display_says_traffic_too()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_traffic_rose"));
        Assert.Contains("Traffic 700 feet above, descending, white", lines);
    }

    // Live 2026-10-30, FL300, an AI intruder: an arrow right of the figure, a 9 by 19 sprite, says which way the traffic is moving.
    [Theory(Skip = NeedsTraffic)]
    [InlineData("v2_nd_cpt_traffic_climbing", 7, "Traffic 900 feet above, climbing: 12 o'clock, ")]
    [InlineData("v2_nd_cpt_traffic_descending", 7, "Traffic 800 feet above, descending: 12 o'clock, ")]
    public void Traffic_says_which_way_it_is_moving(string fixture, int range, string starts)
    {
        var lines = A350NdPage.Read(Nd(fixture), mode: 3, range: range);
        Assert.Contains(lines, l => l.Spoken.StartsWith(starts, StringComparison.Ordinal) && l.Spoken.EndsWith(", white", StringComparison.Ordinal));
    }

    // SURV TRAFFIC's FLT ID DISPLAY ON ND: the target's flight ID and, under it, its speed and wake category, on the other side of the symbol
    // from the figure (live 2026-10-30). It read as a map name of its own and a bare "381 M".
    [Theory(Skip = NeedsTraffic)]
    [InlineData("v2_nd_cpt_traffic_flight_id_above", "Traffic IVAO, 1200 feet above, descending: 12 o'clock, ", ", speed 337, wake M, white")]
    [InlineData("v2_nd_cpt_traffic_flight_id_below", "Traffic IVAO, 500 feet below, descending: 12 o'clock, ", ", speed 348, wake M, white")]
    public void Traffic_says_its_flight_id_speed_and_wake(string fixture, string starts, string ends)
    {
        var lines = A350NdPage.Read(Nd(fixture), mode: 3, range: 6);
        Assert.Contains(lines, l => l.Spoken.StartsWith(starts, StringComparison.Ordinal) && l.Spoken.EndsWith(ends, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("IVAO", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l.Spoken, @"^\d+\s+M"));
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
    [InlineData("v2_nd_cpt_arc_anf_0_5", "Map range: 0.5 NM, cyan", "Taxiway I-Blue, grey: 8 o'clock, 35 m")]
    [InlineData("v2_nd_cpt_arc_anf_1", "Map range: 1 NM, cyan", "Taxiway D North, grey: 4 o'clock, 825 m")]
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

    [Fact(Skip = "needs a 2.0.0 capture: the ARPT SEL and STATUS tabs open")]
    public void The_other_tabs_say_they_are_up()
    {
        Assert.Contains(Lines("v2_nd_cpt_anf_arpt_sel"), l => l.Spoken == "ARPT SEL tab, selected");
        Assert.Contains(Lines("v2_nd_cpt_anf_status"), l => l.Spoken == "STATUS tab, selected");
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
        Assert.Contains("RWY, white; none none, green; M, cyan; ROW LDG DIST:, white; none, green; M, cyan", lines.Where(l => l.Kind == "text").Select(l => l.Spoken));
        var held = Lines("v2_nd_cpt_plan_zoom_landing_tab_10").Select(l => l.Spoken).ToList();
        Assert.Contains("RWY, white; 10 2440, green; M, cyan; ROW LDG DIST:, white; 1490, green; M, cyan", held);
        Assert.Contains("BTV EXIT AT: none M FROM THRESHOLD, cyan", held);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the ARPT SEL tab open, an airport found")]
    public void The_airport_tab_reads_its_choices_and_the_airport_found()
    {
        var lines = Lines("v2_nd_cpt_anf_arpt_sel");
        Assert.Equal("option", Line(lines, "ICAO, selected").Kind);
        Assert.Equal("option", Line(lines, "IATA").Kind);
        Assert.Equal("option", Line(lines, "CITY NAME").Kind);
        Assert.Equal("field", Line(lines, "Airport: VCBI, green").Kind);
        Assert.Equal("button", Line(lines, "ORIGIN button, grey").Kind);
        Assert.Equal("button", Line(lines, "DEST button, grey").Kind);
        Assert.Equal("button", Line(lines, "ALTN button, grey").Kind);
        Assert.Equal("button", Line(lines, "DISPLAY AIRPORT button, grey").Kind);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "BANDARANAIKE INTL COLOMBO, green");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "VCBI CMB, green");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "07°10.8N/079°53.1E, green");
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

    [Fact(Skip = "needs a 2.0.0 capture: the STATUS tab open")]
    public void The_status_tab_reads_its_databases()
    {
        var lines = Lines("v2_nd_cpt_anf_status");
        Assert.Equal("button", Line(lines, "SWAP button").Kind);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken.Contains("ACTIVE DATABASE", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken.Contains("AIRPORT DATABASE", StringComparison.Ordinal));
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

    // A name off the screen (runway 05's ident behind the panel at the 0.5 NM zoom) reads with no click: the map moves first.
    [Fact]
    public void The_maps_names_read_where_they_lie_and_can_be_clicked()
    {
        var lines = Lines("v2_nd_cpt_arc_anf_0_5");
        var k = Line(lines, "Taxiway K, grey: 10 o'clock, 345 m");
        Assert.Equal("map", k.Kind);
        Assert.InRange(k.ClickX, 215, 240);
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "Runway 05, white: 6 o'clock, 1.2 km, off the screen");
    }

    [Fact(Skip = "needs a 2.0.0 capture: ROSE at an airport map zoom")]
    public void A_rose_map_scales_its_half_range_mark()
    {
        // The same stand at the same zoom as the ARC map: the mark says 0.1 where ARC's says 0.2.
        Assert.Contains(Lines("v2_nd_cpt_nav_zoom_0_2"), l => l.Spoken == "Stand A7, cyan: 2 o'clock, 75 m");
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

    [Fact(Skip = "needs a 2.0.0 capture: the RWY filter's list open")]
    public void An_open_list_comes_first_and_its_items_are_clicked()
    {
        var lines = Lines("v2_nd_cpt_anf_item_list");
        Assert.Equal("menu", lines[0].Kind);
        Assert.Equal(new[] { "05", "23" }, lines.Where(l => l.Kind == "menu").Select(l => l.Spoken));
    }

    [Fact(Skip = "needs a 2.0.0 capture: the ERASE ALL CROSSES dialog")]
    public void A_dialog_says_what_it_asks_before_its_buttons()
    {
        var lines = Lines("v2_nd_cpt_anf_erase_dialog");
        Assert.Equal("ERASE ALL CROSSES, white", lines[0].Spoken);
        Assert.Equal("CANCEL button", lines[1].Spoken);
        Assert.Equal("CONFIRM button", lines[2].Spoken);
    }

    [Fact(Skip = "needs a 2.0.0 capture: a cross and a flag on the airport map")]
    public void The_marks_on_the_map_read_where_they_lie_and_are_clicked()
    {
        var lines = Lines("v2_nd_cpt_anf_marks");
        var flag = Assert.Single(lines, l => l.Spoken.StartsWith("Flag:", StringComparison.Ordinal));
        var cross = Assert.Single(lines, l => l.Spoken.StartsWith("Cross:", StringComparison.Ordinal));
        Assert.Equal("map", flag.Kind);
        Assert.Equal("map", cross.Kind);
    }

    [Fact(Skip = "needs a 2.0.0 capture: MAP DATA with a runway chosen, its rows")]
    public void Placeholder_dashes_in_a_panels_rows_are_not_read()
    {
        var lines = Lines("v2_nd_cpt_anf_map_data_runway");
        Assert.Contains(lines, l => l.Spoken == "RWY, white; 12L, green; TORA, white; 4050, green; M, cyan");
        Assert.Contains(lines, l => l.Spoken == "LDA, white; 0, green; M, cyan");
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

    // ---- BTV on the airport map ----

    // Live 2026-10-30, M9 set as OMDB 12L's exit on a wet runway: "RWY 12L - 3900 M - WET-5", "EXIT M9 2087 M", "ROT 63''",
    // "TURNAROUND 152'/169'" (the brakes' cooling after MAX and after IDLE reverse) at the ND's top left.
    [Fact(Skip = NeedsLanding)]
    public void The_btv_block_reads_by_name()
    {
        var shown = Lines("v2_nd_cpt_anf_btv_set").Where(l => l.Kind == "text").Select(l => l.Spoken).ToList();
        Assert.Contains("Landing runway: 12L, 3900 M, WET-5, green", shown);
        Assert.Contains("BTV exit: M9, 2087 M, green", shown);
        Assert.Contains("Runway occupancy: 63 seconds, green", shown);
        Assert.Contains("Turnaround: 152 minutes with max reverse, 169 minutes with idle reverse, green", shown);
        Assert.DoesNotContain(shown, l => l.StartsWith("Wind: 12L", StringComparison.Ordinal));   // the wind's place, when it is drawn
    }

    // Live 2026-10-30: the BTV exit's name on the runway turns cyan, the stands' colour, and it read among the buildings.
    [Fact(Skip = NeedsLanding)]
    public void The_btv_exit_is_a_taxiway_never_a_building()
    {
        var shown = Lines("v2_nd_cpt_anf_btv_set").Where(l => l.Kind == "text").Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(shown, l => l.StartsWith("Stands and buildings:", StringComparison.Ordinal) && l.Contains("M9", StringComparison.Ordinal));
        Assert.Contains(shown, l => l.StartsWith("Taxiways:", StringComparison.Ordinal) && l.Contains("M9", StringComparison.Ordinal));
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
    [Fact(Skip = NeedsLanding)]
    public void The_exit_on_the_runway_is_the_drawing_a_click_lands_on()
    {
        var m9 = Assert.Single(Lines("v2_nd_cpt_anf_btv_set"), l => l.Kind == "map" && l.Spoken.StartsWith("Taxiway M9", StringComparison.Ordinal));
        Assert.StartsWith("Taxiway M9 (BTV exit), cyan:", m9.Spoken);
        var m7a = Assert.Single(Lines("v2_nd_cpt_anf_btv_set"), l => l.Kind == "map" && l.Spoken.StartsWith("Taxiway M7A", StringComparison.Ordinal));
        Assert.DoesNotContain("(BTV exit)", m7a.Spoken);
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

    [Fact(Skip = NeedsLanding)]
    public void A_taxiway_near_the_landing_runway_says_how_far_along_it_is()
    {
        var m7a = Assert.Single(Lines("v2_nd_cpt_anf_btv_set"), l => l.Kind == "map" && l.Spoken.StartsWith("Taxiway M7A,", StringComparison.Ordinal));
        Assert.Contains("on runway 12L, about 1930 m from its threshold", m7a.Spoken);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the ARPT SEL tab with the flight plan's airports")]
    public void The_airport_tabs_fms_airports_say_which_they_are()
    {
        var lines = Lines("v2_nd_cpt_anf_arpt_fms");
        Assert.Contains(lines, l => l.Spoken == "Origin VCBI button");
        Assert.Contains(lines, l => l.Spoken == "Destination OMDB button, grey");
        Assert.Contains(lines, l => l.Spoken == "Alternate OMAA button");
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
    [Fact(Skip = "needs a 2.0.0 capture: the DIR TO panel open on the ND")]
    public void The_direct_to_panels_erase_and_insert_are_buttons()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_dir_to_panel"), mode: 3, range: 8);
        var erase = Assert.Single(lines, l => l.Kind == "button" && l.Spoken == "ERASE * TMPY button, amber");
        Assert.Equal((265f, 647f), (erase.ClickX, erase.ClickY));
        var insert = Assert.Single(lines, l => l.Kind == "button" && l.Spoken == "INSERT * TMPY button, amber");
        Assert.Equal((542f, 647f), (insert.ClickX, insert.ClickY));
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("ERASE INSERT", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Spoken == "DIRECT, selected" || l.Spoken == "DIRECT");
    }

    // Review 3 (M4): a waypoint's menu opens with its title line first, so the selection stayed on an unrelated line; an erase dialog's
    // question has no menu line at all.
    [Fact]
    public void A_menu_or_dialog_just_opened_takes_the_selection()
    {
        MfdLine Line(string kind, string said) => new(kind, said, 1, 1);
        var map = new[] { Line("text", "Ground speed: 0, green"), Line("map", "Taxiway M9: east, 480 m") };
        var menu = new[] { Line("text", "DB407, green"), Line("menu", "FROM P.POS DIR TO"), Line("menu", "DELETE") };
        Assert.Equal(1, A350NdPage.SelectionFor(map, menu));
        Assert.Null(A350NdPage.SelectionFor(menu, menu));   // already open: the pilot's place stands
        Assert.Null(A350NdPage.SelectionFor(menu, map));
        var dialog = new[] { Line("text", "ERASE ALL CROSSES?"), Line("button", "CANCEL button"), Line("button", "ERASE button") };
        Assert.Equal(0, A350NdPage.SelectionFor(map, dialog));
        Assert.Null(A350NdPage.SelectionFor(dialog, dialog));
    }

    // The plan's runway on a range map: it is no taxiway, and it says where it lies, once, as the map's other names do.
    [Fact(Skip = NeedsRoute)]
    public void A_range_map_says_where_the_plans_runway_is()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_arrival_arc_40"));
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("Taxiway", StringComparison.Ordinal));
        var runway = Assert.Single(lines, l => l.Kind == "map" && l.Spoken.StartsWith("OMDB 12L, white: ", StringComparison.Ordinal));
        Assert.Contains("o'clock", runway.Spoken);
    }

    // On a range map a name can be clicked and says where it lies: ALF, the stand's navaid, 8 NM out at 1 o'clock on ARC at 10, 20 and
    // 320 NM (its label stands beside its symbol: the nearer it is drawn to the aircraft, the more the label's offset weighs). Fix round
    // 1's one scale (240.4 px for half the range, where 1.2.8's ARC took 482 for the whole) moves ARC 20's 8.24 NM to 8.26: 8.3.
    [Theory]
    [InlineData("v2_nd_cpt_arc_10", "ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_cpt_arc_20", "ALF, cyan: 1 o'clock, 8.3 NM")]
    [InlineData("v2_nd_fo_arc_20", "ALF, cyan: 1 o'clock, 8.3 NM")]
    public void On_a_range_the_names_on_the_map_can_be_clicked_and_say_where_they_lie(string fixture, string said)
    {
        var alf = Line(Lines(fixture), said);
        Assert.Equal("map", alf.Kind);
        Assert.DoesNotContain(Lines(fixture), l => l.Kind == "text" && l.Spoken == "ALF, cyan");
    }

    [Fact(Skip = NeedsRoute)]
    public void On_a_range_the_routes_names_can_be_clicked_and_say_where_they_lie()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_cruise_arc_320"), mode: 3, range: 10);
        var tvm = Line(lines, "TVM, green: 3 o'clock, 190 NM");   // 113 + 80 along the route, F-PLN page
        Assert.Equal("map", tvm.Kind);
        Assert.InRange(tvm.ClickX, 690, 710);
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken.StartsWith("BASUR, green: 3 o'clock, 110 NM", StringComparison.Ordinal));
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

    [Fact(Skip = NeedsRoute)]
    public void A_plan_map_says_where_a_name_lies_from_its_centre()
    {
        var lines = A350NdPage.Read(Nd("v2_nd_cpt_cruise_plan_320"));
        Assert.Contains(lines, l => l.Kind == "map" && l.Spoken.StartsWith("BASUR, green: north west, 110 NM from the map's center", StringComparison.Ordinal));
    }

    // 1.2.8 took the range from the side's knob, and a name read with no place without it. On 2.0.0 the ND says its own range: the knobs
    // are not needed for a place.
    [Fact]
    public void Without_the_knobs_a_name_still_reads_where_it_lies()
    {
        Assert.Contains(A350NdPage.Read(Nd("v2_nd_cpt_arc_10"), mode: null, range: null), l => l.Kind == "map" && l.Spoken == "ALF, cyan: 1 o'clock, 8.3 NM");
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

    [Fact(Skip = NeedsRoute)]
    public void A_waypoints_menu_reads_its_title_first()
    {
        var lines = Lines("v2_nd_cpt_cruise_wpt_menu");
        Assert.Equal("TVM, green", lines[0].Spoken);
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

    // Plan 24, the flight of 2026-11-03 (VCBI to VCBI, ARC 40 NM): the flight path's symbols with no name of their own, each by its
    // sprite in NDElements.png and named as the FlyByWire A32NX's guide names them (the A350's are the same). 2.0.0's captures draw
    // none of these sprites yet (every shape of the ND's 2.0.0 captures is untextured).
    [Fact(Skip = NeedsSprites)]
    public void The_status_display_says_the_path_symbols()
    {
        Assert.Contains("Top of descent, white", A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_cruise_tod")));
        var descent = A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_descent_path"));
        Assert.Contains("Decelerate point, magenta", descent);
        Assert.Contains("Speed change, magenta", descent);
        Assert.Contains("Intercept point, cyan", descent);
        Assert.Contains("Level off in descent, cyan", descent);
    }

    [Fact(Skip = NeedsSprites)]
    public void The_window_says_where_each_path_symbol_lies()
    {
        var lines = Lines("v2_nd_cpt_cruise_tod").Select(l => l.Spoken).ToList();
        Assert.Contains("Top of descent, white: 11 o'clock, 39 NM", lines);
        Assert.DoesNotContain("Top of descent, white", lines);   // said once, with its place
    }

    // Plan 24's flight (2026-11-03): the circled 1 and 2 are the CDA function's flap points, the latest place to select CONF 1 and CONF 2
    // for the approach's profile. The first officer's ROSE NAV at 80 NM.
    [Fact(Skip = NeedsSprites)]
    public void The_cda_flap_points_are_read()
    {
        var capture = Nd("v2_nd_fo_rose_cda_flap_points");
        var nd = A350GroundDisplays.ReadNd(capture);
        Assert.Contains("Flap 1 point, white", nd);
        Assert.Contains("Flap 2 point, white", nd);
        var lines = A350NdPage.Read(capture, mode: 2, range: 8).Select(l => l.Spoken).ToList();
        Assert.Contains(lines, l => l.StartsWith("Flap 1 point, white: 7 o'clock, ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Flap 2 point, white: 7 o'clock, ", StringComparison.Ordinal));
    }

    /// <summary>The flaps capture with one sprite moved to another place in its atlas (the draw picks a symbol's colour by its sprite).</summary>
    private static A350DrawCapture WithSprite(float fromX, float fromY, float toX, float toY)
    {
        var capture = Nd("v2_nd_fo_rose_cda_flap_points");
        var shapes = capture.Shapes!.Select(s => s.Image != 0 && Math.Abs(s.X0 - s.PatternX - fromX) < 1 && Math.Abs(s.Y0 - s.PatternY - fromY) < 1
            ? s with { PatternX = s.X0 - toX, PatternY = s.Y0 - toY } : s).ToList();
        return capture with { Shapes = shapes };
    }

    // The atlas's other colours of the same symbols: the amber flap points (VFE exceeded), the white decelerate point (speed selected;
    // magenta while managed) and the cyan top of descent.
    [Theory(Skip = NeedsSprites)]
    [InlineData(414, 376, 446, 376, "Flap 1 point, amber")]
    [InlineData(478, 376, 510, 376, "Flap 2 point, amber")]
    [InlineData(690, 320, 658, 320, "Decelerate point, white")]
    [InlineData(508, 289, 608, 289, "Top of descent, cyan")]
    public void Each_path_symbol_reads_in_its_sprites_colour(float fromX, float fromY, float toX, float toY, string said)
    {
        Assert.Contains(said, A350GroundDisplays.ReadNd(WithSprite(fromX, fromY, toX, toY)));
    }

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

    // Unmeasured: no capture has the selected heading off the left end, so where the figure stands there and its local place are
    // unknown. Today such a figure is not taken as the selected heading and falls to the ND's other texts: a bare "NNN, cyan".
    [Fact(Skip = "needs a 2.0.0 capture: selected heading off the scale's left end")]
    public void The_selected_heading_off_the_scales_left_end_reads()
    {
        Assert.Contains("Selected heading: 200, cyan", A350GroundDisplays.ReadNd(Nd("v2_pfd_cpt_flight_turn_left_off_scale")));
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
    // is drawn only where the simulator's selected heading lay off the scale, the turn right of both sides (320 selected, 245 flown).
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
                && Math.Abs(t.LocalX - 748) < 0.5f && Math.Abs(t.LocalY - 210) < 0.5f).ToList();
            if (raw.Count > 0)
            {
                found.Add(file);
                Assert.All(raw, t => Assert.True(Math.Abs(t.X - 750.34f) < 0.5f && Math.Abs(t.Y - 203.57f) < 0.5f, $"{file}: {t}"));
            }
            Assert.Equal(raw, nd.Texts.Where(A350NdMap.IsSelectedHeadingFigure).ToList());
        }
        Assert.Equal(115, withNd);  // 110 before the five of TJSJ, 2026-12-22 (v2_nd_cpt_plan_zoom_landing_tab_* and _map_menu*: the
                                    // airport map's LANDING tab and click menu); 109 before the owner's descent of 2026-12-21 (v2_pfd_cpt_descent_circled_1):
                                    // with the seven captain's units of the flight to EDDB (v2_pfd_cpt_flight2_*, plan v2-04 Task F1) and
                                    // its departure's plan point (v2_nd_cpt_departure_plan_point_1150, Task F3), then sequenced
                                    // (v2_nd_cpt_sequenced_plan_point_1150, Task F3b), and the three units at the EDDB 06R threshold
                                    // with LS on (v2_pfd_*_ils_threshold_*, Task F5), and the six at its far end
                                    // (v2_pfd_*_ils_far_end_*, Task F5 fix round 1), and the seven on its centerline
                                    // about the glideslope (v2_pfd_*_ils_rwy_*, fix round 2)
        Assert.Equal(new[] { "v2_pfd_cpt_flight_turn_right.json", "v2_pfd_fo_flight_turn_right.json" }, found);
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
