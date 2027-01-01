using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task F3: a flight plan point whose name is digits. On the ground at EDDB with a departure from 06R loaded
/// (2026-12-19), the departure's first leg ends at 1150 ft and the FMS names that point "1150": the ND draws it as the TO waypoint in its
/// top right corner ("1150" white at 654,36) and on the map beside its white waypoint symbol ("1150" white at 417,598.6, the diamond
/// centred at 404,583.6, where the green route line starts). Alone, "1150, white" said a value nothing named.
/// <c>v2_nd_cpt_departure_plan_point_1150</c> is the captain's inner unit as the display service read it.</summary>
public class A350NdPlanPointTests
{
    private static IReadOnlyList<string> Read() =>
        A350GroundDisplays.ReadNd(A350Fixtures.OwnOf("v2_nd_cpt_departure_plan_point_1150.json", "ND")!);

    [Fact]
    public void A_plan_point_named_by_digits_is_read_as_a_waypoint()
    {
        var lines = Read();
        Assert.Contains("Waypoint 1150, white", lines);
        Assert.DoesNotContain("1150, white", lines);
    }

    [Fact]
    public void The_to_waypoint_line_is_unchanged() =>
        Assert.Contains("To waypoint: 1150, white; track 064°, green; 2.8 NM, green", Read());

    [Fact]
    public void Names_with_a_letter_read_as_before()
    {
        var lines = Read();
        Assert.Contains("TEBGO, green", lines);
        Assert.Contains("EDDB, white", lines);
    }

    [Fact]
    public void No_line_of_the_ND_is_a_bare_number()
    {
        var bare = Read().Where(A350UnlabelledLine.Is).ToList();
        Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_plan_point_reads_the_same_under_a_comma_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var lines = Read();
            Assert.Contains("Waypoint 1150, white", lines);
            Assert.Contains("To waypoint: 1150, white; track 064°, green; 2.8 NM, green", lines);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // Plan v2-04, Task F3b: the same point after the FMS sequenced it (two take-offs later, still on the ground at EDDB): the F-PLN's
    // FROM row, the TO waypoint now DB552. The map draws "1150" green at 416.98,565.88 beside a green waypoint symbol (a 20.2 px stroke
    // centred at 404,550.9): the same symbol, 13 px left of and 15 px above its label, as the white one beside the TO waypoint's label
    // above and as TEBGO's and DB552's. The symbol, not the name, is the proof. v2_nd_cpt_sequenced_plan_point_1150 is the captain's
    // inner unit as the display service read it; its PFD holds fills whose four coordinates are NaN.
    private const string Sequenced = "v2_nd_cpt_sequenced_plan_point_1150.json";

    private static IReadOnlyList<string> ReadSequenced() => A350GroundDisplays.ReadNd(A350Fixtures.OwnOf(Sequenced, "ND")!);

    [Fact]
    public void A_sequenced_plan_point_named_by_digits_is_read_as_a_waypoint()
    {
        var lines = ReadSequenced();
        Assert.Contains("Waypoint 1150, green", lines);
        Assert.DoesNotContain("1150, green", lines);
    }

    [Fact]
    public void No_line_of_the_ND_is_a_bare_number_after_the_point_is_sequenced()
    {
        var bare = ReadSequenced().Where(A350UnlabelledLine.Is).ToList();
        Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
    }

    [Fact]
    public void A_number_with_no_waypoint_symbol_is_not_renamed()
    {
        // F3's capture reads exactly as before this task, its range rings and scales included (but the runway's ident under EDDB,
        // "06R, white" before fix round 1, now named: The_maps_runway_ident_is_named).
        Assert.Equal(new[]
        {
            "Ground speed: 0, green", "True airspeed: ---, green", "Wind: ---/---, green", "Range rings: 20, 30, cyan",
            "To waypoint: 1150, white; track 064°, green; 2.8 NM, green", "Vertical display range: 0 10 20 30 40, cyan",
            "Vertical display altitudes: 15000 10000 5000 0, white", "LS course: 064, magenta", "Waypoint 1150, white", "EDDB, white", "Runway 06R, white", "Navaid BBI, cyan",
            "TA ONLY, white", "TEBGO, green",
        }, Read());
        // The sequenced capture: every line as before the task but the point's ("1150, green" then) and the runway's ident ("06R, white"
        // then), the range rings 2.5 to 10 too.
        Assert.Equal(new[]
        {
            "Ground speed: 0, green", "True airspeed: ---, green", "Wind: ---/---, green", "Range rings: 5, 7.5, cyan",
            "To waypoint: DB552, white; track 244°, green; 12.8 NM, green", "Vertical display range: 0 2.5 5 7.5 10, cyan",
            "Vertical display altitudes: FL 30 20 10 0, white", "Vertical display: VIEW ALONG ACFT TRK, white", "Selected heading: 063, cyan", "LS course: 064, magenta",
            "Waypoint 1150, green", "EDDB, white", "Runway 06R, white", "Navaid BBI, cyan", "TA ONLY, white", "NAV PRIMARY, white",
        }, ReadSequenced());
        // The same label with its symbol taken away keeps its plain reading, though its digits are the TO waypoint's name (F3's review,
        // Minor 1: a constraint figure or a ring's number equal to a plan point's name is no waypoint).
        var own = A350Fixtures.OwnOf("v2_nd_cpt_departure_plan_point_1150.json", "ND")!;
        var bare = own with { Shapes = own.Shapes!.Where(s => !(s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "white"
            && Math.Abs(s.X1 - s.X0 - 20.2f) < 0.5f && Math.Abs(s.Y1 - s.Y0 - 20.2f) < 0.5f)).ToList() };
        Assert.Equal(own.Shapes!.Count - 1, bare.Shapes!.Count);
        var lines = A350GroundDisplays.ReadNd(bare);
        Assert.Contains("1150, white", lines);
        Assert.DoesNotContain("Waypoint 1150, white", lines);
    }

    // The second flight's departure from EDHI 05 names its first point "500" (v2_pfd_cpt_flight2_ready_for_takeoff, the TO waypoint): on
    // the map the symbol's middle is 13 px left of and 15 px above the label, in the vertical display 7 px left of and 16 px above the
    // label. Both read as the waypoint they are, the vertical display's on its two scales.
    [Fact]
    public void A_plan_point_named_by_digits_in_the_vertical_display_is_read_as_a_waypoint()
    {
        var lines = ReadReadyForTakeoff();
        Assert.Single(lines, l => l == "Waypoint 500, white");
        Assert.Contains("Vertical display: 500, white: 1.5 NM, 1000 feet; at or above 500 feet, magenta", lines);
        Assert.DoesNotContain("500, white", lines);
    }

    private const string ReadyForTakeoff = "v2_pfd_cpt_flight2_ready_for_takeoff.json";

    private static IReadOnlyList<string> ReadReadyForTakeoff() => A350GroundDisplays.ReadNd(A350Fixtures.OwnOf(ReadyForTakeoff, "ND")!);

    // Fix round 1 (the review's Important 1): each place of the symbol holds only in its own part of the ND. In
    // v2_pfd_cpt_flight2_mach_selected the flap 2 point's white "2" (608.43,101.79, in its circle) lies 1.2 and 0.6 px from where the
    // vertical display's place would put TEBGO's map symbol (middle 602.65,86.35); only the symbol's green kept it bare. Coloured white,
    // as a TO waypoint's symbol is, the "2" still reads as drawn: on the map only the map's place counts, within half a pixel. Task F5:
    // the "2" is drawn in its circle, so it reads as a circled figure on its own line, beside TEBGO's.
    [Fact]
    public void A_digit_beside_another_points_symbol_is_not_renamed()
    {
        var own = A350Fixtures.OwnOf("v2_pfd_cpt_flight2_mach_selected.json", "ND")!;
        static bool TebgoSymbol(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 20.2f) < 0.5f
            && Math.Abs((s.X0 + s.X1) / 2 - 602.65f) < 0.2f && Math.Abs((s.Y0 + s.Y1) / 2 - 86.35f) < 0.2f;
        Assert.Single(own.Shapes!, TebgoSymbol);
        var white = own with { Shapes = own.Shapes!.Select(s => TebgoSymbol(s) ? s with { Colour = new A350Rgba(1, 1, 1, 1) } : s).ToList() };
        var lines = A350GroundDisplays.ReadNd(white);
        Assert.Contains("Flaps 2 point, white", lines);
        Assert.Contains("TEBGO, green", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Waypoint 2", StringComparison.Ordinal));
    }

    // Fix round 1 (item 2): a runway's ident is drawn exactly under its airport's ident, on the map 18 px under (EDDB over 06R, EDHI over
    // 05: 13 pairs in the ND fixtures, each 0.0 px across and 18.0 px down), in the vertical display 20 px under (5 pairs, 0.0 and 20.0).
    // On the map the two read as two lines; "06R" passed the unlabelled check only by its letter, "05" read bare ("05, white"). The ident
    // now says what it is, as drawn: "Runway 05, white" after "EDHI, white".
    [Fact]
    public void The_maps_runway_ident_is_named()
    {
        var lines = ReadReadyForTakeoff();
        Assert.Contains("EDHI, white", lines);
        Assert.Contains("Runway 05, white", lines);
        Assert.DoesNotContain("05, white", lines);
        var bare = lines.Where(A350UnlabelledLine.Is).ToList();
        Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
    }

    // The vertical display joins its airport and runway in one line; with the ident named as the map's is: "EDHI runway 05". On the final
    // approach to EDDB (v2_pfd_cpt_flight2_final_gs_loc) its "06R" at 338.32,943.5 was taken for the display's white caption, so the
    // display said "06R, white" and "EDDB" as a waypoint: the ident under the airport is no caption.
    [Fact]
    public void The_vertical_displays_runway_ident_is_named()
    {
        Assert.Contains("Vertical display: EDHI runway 05, white: 0.5 NM, 0 feet", ReadReadyForTakeoff());
        var final = A350GroundDisplays.ReadNd(A350Fixtures.OwnOf("v2_pfd_cpt_flight2_final_gs_loc.json", "ND")!);
        Assert.DoesNotContain("Vertical display: 06R, white", final);
        Assert.Contains(final, l => l.StartsWith("Vertical display: EDDB runway 06R, white", StringComparison.Ordinal));
        var bare = final.Where(A350UnlabelledLine.Is).ToList();
        Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
    }

    // The proof is the place: the same "05" with its airport's ident moved one pixel aside reads as drawn.
    [Fact]
    public void A_number_under_no_airport_ident_is_not_named_a_runway()
    {
        var own = A350Fixtures.OwnOf(ReadyForTakeoff, "ND")!;
        static bool MapEdhi(DrawnText t) => t.Text.Trim() == "EDHI" && Math.Abs(t.Y - 659.56f) < 0.1f;
        Assert.Single(own.Texts, MapEdhi);
        var moved = own with { Texts = own.Texts.Select(t => MapEdhi(t) ? t with { X = t.X + 1 } : t).ToList() };
        var lines = A350GroundDisplays.ReadNd(moved);
        Assert.Contains("05, white", lines);
        Assert.DoesNotContain("Runway 05, white", lines);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_sequenced_point_reads_the_same_under_a_comma_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var lines = ReadSequenced();
            Assert.Contains("Waypoint 1150, green", lines);
            Assert.Contains("Range rings: 5, 7.5, cyan", lines);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // The capture's NaN fills (fourteen, every coordinate NaN, black and grey, on the PFD) pass through the unit split's arithmetic: the
    // PFD's lines say none of it.
    [Fact]
    public void The_pfd_beside_it_says_no_non_finite_number()
    {
        var pfd = A350Fixtures.OwnOf(Sequenced, "PFD")!;
        Assert.Equal(14, pfd.Shapes!.Count(s => float.IsNaN(s.X0) && float.IsNaN(s.Y0) && float.IsNaN(s.X1) && float.IsNaN(s.Y1)));
        var lines = A350Pfd.Read(pfd);
        Assert.NotEmpty(lines);
        Assert.DoesNotContain(lines, l => l.Contains("NaN", StringComparison.Ordinal) || l.Contains("Infinity", StringComparison.Ordinal)
            || l.Contains('∞'));
        var bare = lines.Where(A350UnlabelledLine.Is).ToList();
        Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
    }
}
