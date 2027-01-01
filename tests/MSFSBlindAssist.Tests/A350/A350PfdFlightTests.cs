using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task 4b: the PFD read in flight. Each fixture is a whole inner unit captured over the North Sea on 2026-12-19:
/// <c>v2_pfd_cpt_flight_&lt;state&gt;</c> the captain's
/// (PFD left), <c>v2_pfd_fo_flight_&lt;state&gt;</c> the first officer's (PFD right). The expected values are the
/// simulator's own read just before and just after each capture: where a value moved, the reading lies between the two ends, widened by
/// the reader's own rounding (a whole knot, a whole degree of heading or bank, a tenth of a degree of pitch, hundreds of feet a minute).</summary>
public class A350PfdFlightTests
{
    internal static A350DrawCapture Own(string side, string state) => A350Fixtures.OwnOf($"v2_pfd_{side}_flight_{state}.json", "PFD")!;

    internal static IReadOnlyList<string> Read(string side, string state) => A350Pfd.Read(Own(side, state));

    /// <summary>The simulator's values: IAS (kt), altitude (ft; null where it was not recorded), vertical speed (ft/min), pitch (up positive),
    /// bank (right positive), heading (magnetic), each as its two ends.</summary>
    private static readonly Dictionary<string, ((double, double) Ias, (double, double)? Alt, (double, double) Vs, (double, double) Pitch,
        (double, double) Bank, (double, double) Heading)> Table = new()
    {
        ["level_8000"] = ((215.2, 215.2), (8001, 8001), (-4, 2), (3.5, 3.5), (-0.1, 0.2), (284.1, 284.1)),
        ["hdg_mode"] = ((215.1, 215.1), (8000, 8000), (0, 2), (3.5, 3.5), (0.1, 0.1), (284.0, 284.0)),
        ["turn_left"] = ((215.0, 215.0), (7997, 7999), (-72, -72), (3.6, 3.6), (-22.2, -14.8), (273.6, 279.8)),
        ["turn_left_2"] = ((213.2, 213.8), null, (76, 79), (3.8, 3.8), (-17.3, -17.3), (250.1, 250.1)),
        ["op_climb_start"] = ((213.9, 216.1), (8092, 8092), (617, 823), (5.0, 5.5), (-2.3, -0.9), (240.4, 240.4)),
        ["op_climb"] = ((214.8, 216.9), (8547, 8723), (2256, 2345), (8.4, 8.7), (-0.2, 0.1), (240.0, 240.0)),
        ["alt_star_10000"] = ((214.1, 214.5), (9830, 9909), (661, 1066), (4.7, 5.6), (0.2, 0.2), (239.9, 239.9)),
        ["alt_captured_10000"] = ((214.3, 214.8), (9998, 10002), (11, 59), (3.6, 3.6), (0.1, 0.1), (239.9, 239.9)),
        ["level_10000"] = ((214.8, 214.8), (10002, 10002), (-10, 1), (3.5, 3.5), (0.1, 0.1), (240.0, 240.0)),
        ["turn_right"] = ((214.7, 214.9), (9996, 10000), (-65, -46), (3.5, 3.5), (17.3, 24.6), (245.7, 253.4)),
        ["vs_descent"] = ((212.2, 212.2), (9896, 9963), (-1337, -908), (0.5, 1.3), (23.4, 25.1), (294.6, 303.3)),
        ["trk_fpa"] = ((212.1, 212.7), (9619, 9716), (-1382, -1290), (0.4, 0.6), (5.1, 10.3), (313.9, 316.4)),
        ["fpa_descent"] = ((216.2, 216.2), (8366, 8470), (-1404, -1402), (0.3, 0.3), (0.0, 0.0), (318.5, 318.5)),
        ["mach_selected"] = ((215.9, 216.3), (8033, 8126), (-1313, -1308), (0.5, 0.5), (0.1, 0.3), (318.3, 318.3)),
        ["vs_descent_2"] = ((217.0, 217.4), (7776, 7870), (-1297, -1293), (0.5, 0.5), (-0.1, -0.1), (318.4, 318.4)),
        ["op_descent_start"] = ((217.8, 218.4), (7036, 7189), (-2550, -2015), (-2.8, -1.6), (0.0, 0.0), (318.4, 318.4)),
        ["op_descent"] = ((220.0, 220.0), (5621, 5788), (-2350, -2329), (-2.0, -2.0), (0.0, 0.0), (318.3, 318.3)),
        ["op_descent_4000"] = ((218.1, 218.3), (4108, 4289), (-2422, -2406), (-2.5, -2.5), (0.0, 0.0), (318.3, 318.3)),
        ["alt_star_2000_ra_2600"] = ((218.4, 219.0), (2669, 2866), (-2571, -2406), (-2.9, -2.3), (-1.0, -0.5), (318.7, 319.1)),
        ["alt_star_2000"] = ((219.0, 219.0), (2189, 2301), (-1559, -1169), (-0.1, 0.8), (-1.9, -1.6), (319.2, 319.5)),
        ["level_2000"] = ((218.8, 219.1), (1997, 2001), (-44, -10), (3.3, 3.3), (-0.3, -0.3), (318.5, 318.5)),
        ["flaps_1"] = ((200.2, 202.0), (2017, 2021), (-68, 82), (1.8, 2.0), (0.0, 0.0), (318.3, 318.3)),
        ["flaps_2"] = ((181.4, 183.2), (2001, 2007), (-46, -41), (1.6, 1.6), (0.0, 0.0), (318.4, 318.4)),
        ["flaps_3"] = ((163.6, 166.7), (2002, 2002), (-34, 14), (1.9, 1.9), (0.1, 0.1), (318.3, 318.3)),
        ["flaps_full"] = ((148.7, 149.8), (1996, 1997), (-14, -11), (2.2, 2.2), (-0.1, -0.1), (318.5, 318.5)),
    };

    /// <summary>Every state the captain's unit was captured in, and the first officer's where it was captured too.</summary>
    public static IEnumerable<object[]> Captures() =>
        Table.Keys.Select(s => new object[] { "cpt", s }).Concat(new[] { "level_8000", "turn_left", "op_climb_start", "level_10000",
            "turn_right", "level_2000", "flaps_full" }.Select(s => new object[] { "fo", s }));

    private static double Number(string line, string label, string unit)
    {
        string rest = line[(label.Length + 2)..];
        return double.Parse(rest[..rest.IndexOf(unit, StringComparison.Ordinal)].Trim(), CultureInfo.InvariantCulture);
    }

    private static void InRange(double value, (double A, double B) range, double widen, string what)
    {
        double lo = Math.Min(range.A, range.B) - widen, hi = Math.Max(range.A, range.B) + widen;
        Assert.True(value >= lo - 1e-9 && value <= hi + 1e-9, $"{what}: read {value.ToString(CultureInfo.InvariantCulture)}, the table {lo.ToString(CultureInfo.InvariantCulture)} to {hi.ToString(CultureInfo.InvariantCulture)}");
    }

    // The speed from the tape's numerals (4.8 px a knot), the altitude from the tape and the drum, the heading from its scale (7.2 px a
    // degree). The altitude is widened by the screen's lag (up to 4 ft) and by one second of the vertical speed:
    // the table's values were read within a second of the capture, and op_climb_start holds one altitude (8092) at 617 to 823 ft/min
    // (the screen 8085 on the captain's side, 8086 on the first officer's). The heading by the reader's whole degree and the table's tenth.
    [Theory]
    [MemberData(nameof(Captures))]
    public void Every_capture_reads_its_speed_altitude_and_heading_within_the_tables_values(string side, string state)
    {
        var lines = Read(side, state);
        var row = Table[state];
        InRange(Number(Assert.Single(lines, l => l.StartsWith("Speed: ", StringComparison.Ordinal)), "Speed", "knots"), row.Ias, 0.5, "speed");
        if (row.Alt is { } alt)
            InRange(Number(Assert.Single(lines, l => l.StartsWith("Altitude: ", StringComparison.Ordinal)), "Altitude", "feet"), alt,
                4 + Math.Max(Math.Abs(row.Vs.Item1), Math.Abs(row.Vs.Item2)) / 60, "altitude");
        // turn_left_2: the table holds one heading (250.1) and one bank (17.3 left) read in a left turn, with no second value; the screen
        // draws 252.1 and 20 left, a moment of the turn before the table's sample: checked one-sided, from the table's value back along
        // the turn (a left turn's heading falls, so it was higher before; 250.1 to 254).
        var heading = row.Heading;
        if (state == "turn_left_2")
            heading = (250.1, 254);
        InRange(Number(Assert.Single(lines, l => l.StartsWith("Heading: ", StringComparison.Ordinal)) + " ", "Heading", " "), heading, 0.6, "heading");
    }

    // Pitch and bank from the horizon the PFD draws (its sky and ground, turned about the attitude's centre), never from a sim variable.
    [Theory]
    [MemberData(nameof(Captures))]
    public void Every_capture_reads_its_pitch_and_bank_from_the_horizon(string side, string state)
    {
        var lines = Read(side, state);
        var row = Table[state];
        string pitch = Assert.Single(lines, l => l.StartsWith("Pitch: ", StringComparison.Ordinal));
        double up = Number(pitch, "Pitch", "degrees") * (pitch.EndsWith(" up", StringComparison.Ordinal) ? 1 : -1);
        InRange(up, row.Pitch, 0.1, "pitch");   // the reader's tenth and the table's tenth
        var bankRange = row.Bank;
        if (state == "turn_left_2")
            bankRange = (-21, -17.3);   // one-sided, as the heading in the test above: the bank the turn held before the table's sample
        string bank = Assert.Single(lines, l => l.StartsWith("Bank: ", StringComparison.Ordinal));
        if (bank == "Bank: wings level")
            Assert.True(Math.Min(bankRange.Item1, bankRange.Item2) < 1 && Math.Max(bankRange.Item1, bankRange.Item2) > -1, $"{state}: wings level, the table {bankRange}");
        else
            InRange(Number(bank, "Bank", "degrees") * (bank.EndsWith(" right", StringComparison.Ordinal) ? 1 : -1), bankRange, 0.5, "bank");
    }

    [Fact]
    public void The_named_attitudes_read_as_the_evidence_says()
    {
        Assert.Contains("Pitch: 3.5 degrees up", Read("cpt", "level_8000"));
        Assert.Contains("Bank: wings level", Read("cpt", "level_8000"));
        Assert.Contains("Bank: 19 degrees left", Read("cpt", "turn_left"));     // the table 14.8 to 22.2 left
        Assert.Contains("Bank: 19 degrees left", Read("fo", "turn_left"));
        Assert.Contains("Bank: 22 degrees right", Read("cpt", "turn_right"));   // 17.3 to 24.6 right
        Assert.Contains("Bank: 23 degrees right", Read("fo", "turn_right"));
        Assert.Contains("Pitch: 8.6 degrees up", Read("cpt", "op_climb"));       // 8.7 to 8.4
        Assert.Contains("Pitch: 2.0 degrees down", Read("cpt", "op_descent"));   // 2.0 down
        // turn_left_2, the screen's own (the table's single heading and bank were read at another moment of the turn).
        Assert.Contains("Bank: 20 degrees left", Read("cpt", "turn_left_2"));
        Assert.Contains("Heading: 252", Read("cpt", "turn_left_2"));
        // No attitude where the horizon is not drawn (the ATT flag up).
        Assert.DoesNotContain(A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_flags.json", "PFD")!), l => l.StartsWith("Pitch", StringComparison.Ordinal) || l.StartsWith("Bank", StringComparison.Ordinal));
    }

    // The vertical speed is the pointer's text in hundreds of feet a minute; under 200 ft/min none is drawn.
    [Theory]
    [MemberData(nameof(Captures))]
    public void Every_capture_reads_its_vertical_speed(string side, string state)
    {
        var lines = Read(side, state);
        var vs = Table[state].Vs;
        var line = lines.SingleOrDefault(l => l.StartsWith("Vertical speed: ", StringComparison.Ordinal));
        if (Math.Max(Math.Abs(vs.Item1), Math.Abs(vs.Item2)) < 200)
        {
            Assert.Null(line);
            return;
        }
        Assert.NotNull(line);
        Assert.EndsWith(", green", line);
        InRange(Number(line, "Vertical speed", "feet") * (line.Contains(" up,", StringComparison.Ordinal) ? 1 : -1), vs, 100, "vertical speed");
    }

    [Fact]
    public void The_named_vertical_speeds_read_as_the_evidence_says()
    {
        Assert.Contains("Vertical speed: 2300 feet per minute up, green", Read("cpt", "op_climb"));
        Assert.Contains("Vertical speed: 1100 feet per minute down, green", Read("cpt", "vs_descent"));
        Assert.Contains("Vertical speed: 2300 feet per minute down, green", Read("cpt", "op_descent"));
        Assert.DoesNotContain(Read("cpt", "level_8000"), l => l.StartsWith("Vertical speed", StringComparison.Ordinal));
    }

    // Out of the tape's window the selected altitude is drawn twice: the readout at the tape's top or bottom edge (x 688, y 172 or 615)
    // and the tape's own symbol far beyond it (x 676, clipped): said once, from the readout.
    [Theory]
    [InlineData("cpt", "op_climb_start", "Selected altitude: 10000, cyan")]
    [InlineData("fo", "op_climb_start", "Selected altitude: 10000, cyan")]
    [InlineData("cpt", "op_climb", "Selected altitude: 10000, cyan")]
    [InlineData("cpt", "op_descent", "Selected altitude: 2000, cyan")]
    [InlineData("cpt", "vs_descent", "Selected altitude: 6000, cyan")]
    public void A_selected_altitude_off_the_tape_reads_once_from_its_readout(string side, string state, string line)
    {
        var lines = Read(side, state);
        string value = line["Selected altitude: ".Length..^", cyan".Length];
        Assert.Equal(line, Assert.Single(lines, l => l.Contains(value, StringComparison.Ordinal)));
    }

    // Split from A350PfdTests.The_off_scale_selected_heading_is_not_a_speed (its selected speed number on the stand is not captured): in
    // the left turn the selected heading 240 is off the scale, a cyan number at its left end (x 192, y 690) inside the speed tape's band:
    // the selected heading, never a speed.
    [Theory]
    [InlineData("cpt")]
    [InlineData("fo")]
    public void The_off_scale_selected_heading_is_not_a_speed(string side)
    {
        var lines = Read(side, "turn_left");
        Assert.Contains("Selected heading: 240, cyan", lines);
        Assert.DoesNotContain("Selected speed: 240, cyan", lines);
        Assert.Contains("Selected heading: 320, cyan", Read(side, "turn_right"));
    }

    // The selected heading's bug on the scale (a cyan stroke 32.5 x 30 above it), read at its place on the scale. The truths: the FCU's
    // own captures (HDG 318 with MACH and V/S, mach_selected; TRK 323 with FPA, fpa_descent), the off-scale number the same selection
    // draws in the turns (240 in turn_left, 320 in turn_right, before vs_descent and its turn to 320), and hdg_mode's HDG pulled at the
    // heading held (284.0). Every capture that draws it reads it 0.28 degrees past a whole degree (its box 2.0 px right of its place).
    [Theory]
    [InlineData("cpt", "hdg_mode", "Selected heading: 284, cyan")]
    [InlineData("cpt", "turn_left_2", "Selected heading: 240, cyan")]
    [InlineData("cpt", "op_climb_start", "Selected heading: 240, cyan")]
    [InlineData("fo", "op_climb_start", "Selected heading: 240, cyan")]
    [InlineData("cpt", "op_climb", "Selected heading: 240, cyan")]
    [InlineData("cpt", "alt_star_10000", "Selected heading: 240, cyan")]
    [InlineData("cpt", "alt_captured_10000", "Selected heading: 240, cyan")]
    [InlineData("cpt", "level_10000", "Selected heading: 240, cyan")]
    [InlineData("fo", "level_10000", "Selected heading: 240, cyan")]
    [InlineData("cpt", "vs_descent", "Selected heading: 320, cyan")]
    [InlineData("cpt", "trk_fpa", "Selected track: 323, cyan")]
    [InlineData("cpt", "fpa_descent", "Selected track: 323, cyan")]
    [InlineData("cpt", "mach_selected", "Selected heading: 318, cyan")]
    [InlineData("cpt", "vs_descent_2", "Selected heading: 318, cyan")]
    [InlineData("cpt", "op_descent_start", "Selected heading: 318, cyan")]
    [InlineData("cpt", "op_descent", "Selected heading: 318, cyan")]
    [InlineData("cpt", "op_descent_4000", "Selected heading: 318, cyan")]
    [InlineData("cpt", "alt_star_2000_ra_2600", "Selected heading: 318, cyan")]
    [InlineData("cpt", "alt_star_2000", "Selected heading: 318, cyan")]
    [InlineData("cpt", "level_2000", "Selected heading: 318, cyan")]
    [InlineData("fo", "level_2000", "Selected heading: 318, cyan")]
    [InlineData("cpt", "flaps_1", "Selected heading: 318, cyan")]
    [InlineData("cpt", "flaps_2", "Selected heading: 318, cyan")]
    [InlineData("cpt", "flaps_3", "Selected heading: 318, cyan")]
    [InlineData("cpt", "flaps_full", "Selected heading: 318, cyan")]
    [InlineData("fo", "flaps_full", "Selected heading: 318, cyan")]
    [InlineData("cpt", "turn_left", "Selected heading: 240, cyan")]    // off the scale: its number, no bug
    [InlineData("fo", "turn_left", "Selected heading: 240, cyan")]
    [InlineData("cpt", "turn_right", "Selected heading: 320, cyan")]
    [InlineData("fo", "turn_right", "Selected heading: 320, cyan")]
    public void The_selected_heading_reads_off_its_bug_or_its_number(string side, string state, string line) =>
        Assert.Equal(line, Assert.Single(Read(side, state), l => l.StartsWith("Selected heading", StringComparison.Ordinal)
            || l.StartsWith("Selected track", StringComparison.Ordinal)));

    // In RWY TRK (level_8000) no bug is drawn: no selected heading.
    [Theory]
    [InlineData("cpt")]
    [InlineData("fo")]
    public void Without_a_bug_there_is_no_selected_heading(string side) =>
        Assert.DoesNotContain(Read(side, "level_8000"), l => l.StartsWith("Selected heading", StringComparison.Ordinal)
            || l.StartsWith("Selected track", StringComparison.Ordinal));

    // The off-scale number stands at the scale's left or right end only (x 192 or 534, y 690): a stray cyan three-figure number
    // between them, beside a drawn bug, is not the selected heading, and the bug's value is read.
    [Theory]
    [InlineData(300f)]
    [InlineData(356f)]
    [InlineData(450f)]
    public void A_stray_cyan_number_on_the_heading_line_never_replaces_the_bug(float x)
    {
        var cap = Own("cpt", "level_10000");
        cap = cap with { Texts = cap.Texts.Append(new DrawnText("500", x, 690, x, 690, 1, new A350Rgba(0.40f, 0.86f, 1, 1))).ToList() };
        Assert.Equal("Selected heading: 240, cyan", Assert.Single(A350Pfd.Read(cap), l => l.StartsWith("Selected heading", StringComparison.Ordinal)));
    }

    /// <summary>A capture with a second copy of each record that matches <paramref name="match"/>, moved down by 30 px (a tape symbol)
    /// or right (<paramref name="across"/>, a heading scale symbol).</summary>
    private static A350DrawCapture Doubled(A350DrawCapture cap, Func<DrawnShape, bool> match, bool across = false) =>
        cap with
        {
            Shapes = cap.Shapes!.Concat(cap.Shapes!.Where(match).Select(s => across ? s with { X0 = s.X0 + 30, X1 = s.X1 + 30 }
                : s with { Y0 = s.Y0 + 30, Y1 = s.Y1 + 30 })).ToList(),
        };

    private static bool Cyan(DrawnShape s) => A350Rgba.NameOf(s.Colour) == "cyan";

    // One match or none: a symbol whose shape is matched twice is not read (a wrong speed or heading is worse than none).
    [Fact]
    public void A_symbol_matched_twice_is_not_read()
    {
        var gd = Doubled(Own("cpt", "trk_fpa"), s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "green" && s.X0 is >= 115 and < 125);
        Assert.Null(A350Pfd.TapeSymbol(gd, A350Pfd.GreenDot));
        Assert.DoesNotContain(A350Pfd.Read(gd), l => l.StartsWith("Green dot", StringComparison.Ordinal));

        var vfe = Doubled(Own("cpt", "flaps_3"), s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "amber" && s.X0 is >= 105 and < 115);
        Assert.Null(A350Pfd.TapeSymbol(vfe, A350Pfd.VfeNext));
        Assert.DoesNotContain(A350Pfd.Read(vfe), l => l.StartsWith("VFE next", StringComparison.Ordinal));

        var f3 = Own("cpt", "flaps_3");
        var f = f3 with { Texts = f3.Texts.Concat(f3.Texts.Where(t => t.Text.Trim() == "F" && Math.Abs(t.X - 151) <= 3).Select(t => t with { Y = t.Y + 30 })).ToList() };
        Assert.Null(A350Pfd.TapeSymbol(f, A350Pfd.FSpeed));
        Assert.DoesNotContain(A350Pfd.Read(f), l => l.StartsWith("F speed", StringComparison.Ordinal));

        // S: drawn (clipped below the tape) with flaps 1 only.
        var f1 = Own("cpt", "flaps_1");
        Assert.Equal<(double, int)?>((0, -1), A350Pfd.TapeSymbol(f1, A350Pfd.SSpeed));
        var s2 = f1 with { Texts = f1.Texts.Concat(f1.Texts.Where(t => t.Text.Trim() == "S" && Math.Abs(t.X - 151) <= 3).Select(t => t with { Y = t.Y + 30 })).ToList() };
        Assert.Equal(2, s2.Texts.Count(t => t.Text.Trim() == "S" && Math.Abs(t.X - 151) <= 3));
        Assert.Null(A350Pfd.TapeSymbol(s2, A350Pfd.SSpeed));

        var spd = Doubled(Own("cpt", "level_8000"), s => s.Kind == "stroke" && Cyan(s) && s.X0 is >= 120 and < 132);
        Assert.DoesNotContain(A350Pfd.Read(spd), l => l.StartsWith("Selected speed", StringComparison.Ordinal));

        var bug = Doubled(Own("cpt", "level_10000"), s => s.Kind == "stroke" && Cyan(s) && s.Y0 is >= 655 and < 675, across: true);
        Assert.DoesNotContain(A350Pfd.Read(bug), l => l.StartsWith("Selected heading", StringComparison.Ordinal));
        // The originals, once each, are read.
        Assert.Contains("Selected heading: 240, cyan", Read("cpt", "level_10000"));
        Assert.Contains("Selected speed: 215, cyan", Read("cpt", "level_8000"));
    }

    // The radio altitude as the PFD draws it under the aircraft symbol below 2500 ft (in tens of feet, about 15 ft under the sim's own
    // RADIO HEIGHT of the table: 1877 reads 1860, 1867 reads 1850); none above.
    [Theory]
    [InlineData("cpt", "alt_star_2000", 2040)]
    [InlineData("cpt", "level_2000", 1860)]
    [InlineData("fo", "level_2000", 1860)]
    [InlineData("cpt", "flaps_1", 1890)]
    [InlineData("cpt", "flaps_2", 1860)]
    [InlineData("cpt", "flaps_3", 1850)]
    [InlineData("cpt", "flaps_full", 1850)]
    [InlineData("fo", "flaps_full", 1850)]
    public void Below_2500_ft_the_radio_altitude_reads(string side, string state, int feet)
    {
        Assert.Contains($"Radio altitude: {feet.ToString(CultureInfo.InvariantCulture)}, green", Read(side, state));
        Assert.Equal(feet, A350Pfd.RadioAltitude(Own(side, state)));
    }

    // The figure is drawn turned with the bank: at 16 degrees it stands 55 px aside (the ILS 34L intercept at OTHH, 2026-12-24), where it
    // read as a bare "2040, green" and the aircraft had no radio altitude. Its own coordinates stay.
    [Fact]
    public void In_a_turn_the_radio_altitude_reads()
    {
        var level = Own("cpt", "alt_star_2000");
        var turned = level with { Texts = level.Texts.Select(t => t is { LocalX: 359, LocalY: 574 } ? t with { X = t.X + 53, Y = t.Y - 7 } : t).ToList() };
        Assert.NotEqual(level.Texts, turned.Texts);
        var lines = A350Pfd.Read(turned);
        Assert.Contains("Radio altitude: 2040, green", lines);
        Assert.DoesNotContain("2040, green", lines);
        Assert.Equal(2040, A350Pfd.RadioAltitude(turned));
    }

    // The same in a recording: 16 degrees of bank on the ILS 34L intercept at OTHH, 2026-12-24.
    [Fact]
    public void In_a_recorded_turn_the_radio_altitude_reads()
    {
        var pfd = A350Fixtures.OwnOf("v2_unit_inner_right_flight1_170.json", "PFD")!;
        var lines = A350Pfd.Read(pfd);
        Assert.Contains("Bank: 16 degrees right", lines);
        Assert.Contains("Radio altitude: 2500, green", lines);
        Assert.Equal(2500, A350Pfd.RadioAltitude(pfd));
    }

    // Above 2500 ft no radio altitude is drawn; in a turn the pitch ladder's white labels cross its place and are none (a "20" read as
    // one said "Radio altitude: 20" and held the ND's waypoint call-outs as below 400 ft).
    [Theory]
    [InlineData("cpt", "level_8000")]
    [InlineData("fo", "level_8000")]
    [InlineData("cpt", "alt_star_2000_ra_2600")]   // the sim's radio height 2615 to 2431: the PFD drew none in this frame
    [InlineData("cpt", "turn_left")]
    [InlineData("fo", "turn_left")]
    [InlineData("cpt", "turn_right")]
    [InlineData("cpt", "vs_descent")]
    [InlineData("cpt", "trk_fpa")]
    public void Above_2500_ft_there_is_no_radio_altitude(string side, string state)
    {
        Assert.DoesNotContain(Read(side, state), l => l.StartsWith("Radio altitude", StringComparison.Ordinal));
        Assert.Null(A350Pfd.RadioAltitude(Own(side, state)));
    }

    // The flap and slat indication at the bottom left: the position in green between the white S and F; clean, none of the three.
    [Theory]
    [InlineData("cpt", "flaps_1", "Flaps: 1+F, green")]
    [InlineData("cpt", "flaps_2", "Flaps: 2, green")]
    [InlineData("cpt", "flaps_3", "Flaps: 3, green")]
    [InlineData("cpt", "flaps_full", "Flaps: FULL, green")]
    [InlineData("fo", "flaps_full", "Flaps: FULL, green")]
    public void The_flap_indication_reads_its_position(string side, string state, string line)
    {
        var lines = Read(side, state);
        Assert.Equal(line, Assert.Single(lines, l => l.StartsWith("Flaps", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, l => l is "S, white" or "F, white" or "F, green" or "S, green");
    }

    [Theory]
    [InlineData("level_8000")]
    [InlineData("level_2000")]
    [InlineData("op_climb")]
    public void Clean_there_is_no_flap_indication(string state) =>
        Assert.DoesNotContain(Read("cpt", state), l => l.StartsWith("Flaps", StringComparison.Ordinal));

    // The speed tape's symbols: F and S are green letters at x 151 (F at 137 kt with flaps 3; with flaps 2 F, and with flaps 1 S, clipped
    // below the tape), the green dot a green circle drawn clean only (inside the tape's window at 212 to 213 kt, below it from 214 kt),
    // VFE next an amber "=" (255 clean, 212 at 1+F, 195 at 2, 186 at 3: the next configuration's VFE; none at FULL).
    [Theory]
    [InlineData("flaps_3", A350Pfd.FSpeed, 137, 0)]
    [InlineData("flaps_2", A350Pfd.FSpeed, 0, -1)]
    [InlineData("flaps_1", A350Pfd.SSpeed, 0, -1)]
    [InlineData("level_8000", A350Pfd.GreenDot, 0, -1)]
    [InlineData("trk_fpa", A350Pfd.GreenDot, 171, 0)]
    [InlineData("vs_descent", A350Pfd.GreenDot, 171, 0)]
    [InlineData("level_8000", A350Pfd.VfeNext, 255, 0)]
    [InlineData("flaps_1", A350Pfd.VfeNext, 212, 0)]
    [InlineData("flaps_2", A350Pfd.VfeNext, 195, 0)]
    [InlineData("flaps_3", A350Pfd.VfeNext, 186, 0)]
    public void The_tape_symbols_read_their_speed_where_they_are_drawn(string state, string symbol, int knots, int offScale)
    {
        Assert.Equal<(double, int)?>((knots, offScale), A350Pfd.TapeSymbol(Own("cpt", state), symbol));
        var lines = Read("cpt", state);
        string colour = symbol == A350Pfd.VfeNext ? "amber" : "green";
        if (offScale == 0)
            Assert.Equal($"{symbol}: {knots.ToString(CultureInfo.InvariantCulture)}, {colour}", Assert.Single(lines, l => l.StartsWith(symbol + ":", StringComparison.Ordinal)));
        else
            Assert.DoesNotContain(lines, l => l.StartsWith(symbol + ":", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("flaps_full", A350Pfd.VfeNext)]
    [InlineData("flaps_full", A350Pfd.GreenDot)]
    [InlineData("flaps_3", A350Pfd.GreenDot)]
    [InlineData("flaps_1", A350Pfd.GreenDot)]   // the tall green stroke flaps 1 draws on the tape is not the green dot
    [InlineData("level_8000", A350Pfd.FSpeed)]
    [InlineData("level_8000", A350Pfd.SSpeed)]
    public void A_symbol_the_tape_does_not_draw_is_not_shown(string state, string symbol) =>
        Assert.Null(A350Pfd.TapeSymbol(Own("cpt", state), symbol));

    // The selected speed's triangle on the tape (the FCU's 215, then the approach's 195, 175, 160 and 145).
    [Theory]
    [InlineData("level_8000", 215)]
    [InlineData("level_10000", 215)]
    [InlineData("flaps_1", 195)]
    [InlineData("flaps_2", 175)]
    [InlineData("flaps_3", 160)]
    [InlineData("flaps_full", 145)]
    public void The_selected_speed_reads_off_its_triangle(string state, int knots) =>
        Assert.Equal($"Selected speed: {knots.ToString(CultureInfo.InvariantCulture)}, cyan",
            Assert.Single(Read("cpt", state), l => l.StartsWith("Selected speed", StringComparison.Ordinal) || l.StartsWith("Speed target", StringComparison.Ordinal)));

    // The whole window, line by line, in the PC's culture and under comma-decimal ones. Level at 10,000 ft the baro box drew no text in
    // this frame (nor at 5800 ft in op_descent; it did at 8000 and below 5000).
    private static readonly string[] Level10000 =
    {
        "FMA autothrust: SPEED, green",
        "FMA vertical: ALT CRZ, green",
        "FMA lateral: HDG, green",
        "FMA engagement: AP1; 1 FD 2; A/THR, white",
        "Selected altitude: 10000, cyan",
        "Speed: 215 knots",
        "VFE next: 255, amber",
        "Selected speed: 215, cyan",
        "VMAX: 250, red",
        "Short-term managed speed: 250, magenta",
        "Pitch: 3.5 degrees up",
        "Bank: wings level",
        "Flight director: centered, green",
        "Slip index: centered, yellow",
        "Altitude: 10000 feet, green",
        "Heading: 240",
        "Selected heading: 240, cyan",
        "Track: 244, green",
        "Landing gear: down and locked, green",
    };

    private static readonly string[] FlapsFull =
    {
        "FMA autothrust: SPEED, green",
        "FMA vertical: ALT, green",
        "FMA lateral: HDG, green",
        "FMA engagement: AP1; 1 FD 2; A/THR, white",
        "Selected altitude: 2000, cyan",
        "Speed: 149 knots",
        "Selected speed: 145, cyan",
        "VMAX: 186, red",
        "V alpha prot: 114, amber",
        "Short-term managed speed: above the scale, magenta",
        "Speed trend: decreasing to 145 knots, yellow",
        "Pitch: 2.2 degrees up",
        "Bank: wings level",
        "Flight director: centered, green",
        "Slip index: centered, yellow",
        "Altitude: 1995 feet, green",
        "QNH: 995, cyan",
        "Radio altitude: 1850, green",
        "Heading: 318",
        "Selected heading: 318, cyan",
        "Track: 322, green",
        "Flaps: FULL, green",
        "Landing gear: down and locked, green",
    };

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_whole_window_reads_line_by_line_in_any_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(Level10000, Read("cpt", "level_10000"));
            Assert.Equal(Level10000, Read("fo", "level_10000"));
            Assert.Equal(FlapsFull, Read("cpt", "flaps_full"));
            Assert.Equal(FlapsFull, Read("fo", "flaps_full"));
            // A pitch with a decimal and a FMA target with one ("-3.0") keep the point.
            Assert.Contains("Pitch: 8.6 degrees up", Read("cpt", "op_climb"));
            Assert.Contains("FMA vertical: FPA, green; -3.0, cyan; ALT, cyan", Read("cpt", "fpa_descent"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // No bare number: every line of every flight capture has its label (a flag or message has its words), so neither the pitch ladder's,
    // the speed tape's nor the heading scale's numerals, nor a tape letter, read on their own.
    [Fact]
    public void Every_line_of_every_flight_capture_has_a_label()
    {
        var files = Directory.GetFiles(A350Fixtures.Dir, "v2_pfd_*_flight_*.json");
        Assert.Equal(32, files.Length);
        foreach (var file in files)
            foreach (var line in A350Pfd.Read(A350Fixtures.OwnOf(Path.GetFileName(file), "PFD")!))
            {
                int colour = line.LastIndexOf(", ", StringComparison.Ordinal);
                string head = colour < 0 ? line : line[..colour];
                Assert.True(head.Any(char.IsLetter) && head.Length > 1, $"{Path.GetFileName(file)}: \"{line}\" has no label");
            }
    }
}
