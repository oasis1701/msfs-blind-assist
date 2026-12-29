using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The PFD read from the EFIS draw. Fixtures: the captain's EFIS on the stand at VCBI, IRs aligned, FDs on, and
// in a climb through 2940 ft (2026-10-27). The altitude window is at y 389 (the tape's labels, 0.35 px a foot,
// and the drum's tens, 21.75 px per 20 ft, agree there, in flight and on the stand); 219 degrees magnetic put
// the heading index at x 359, 7 px a degree.
public class A350PfdTests
{
    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture(name + ".json");

    // The fixtures below are whole unit draws (the PFD on one half, the ND on the other), some with texts a test added untagged; the
    // reader takes the PFD's own capture, as a screen reading holds it, so each is cut into its two displays first
    // (A350DarkTests.CutInTwo, by the unit splitter) and its PFD half read. A350PfdOwnTests read the PFD from its own screen.
    private static IReadOnlyList<string> PfdOf(A350DrawCapture unit, int side) => A350Pfd.Read(PfdHalf(unit, side));

    private static A350Pfd.PfdRead PartsOf(A350DrawCapture unit, int side) => A350Pfd.ReadParts(PfdHalf(unit, side));

    /// <summary>The PFD's own capture of a unit draw: the captain's is its left half, the first officer's its right.</summary>
    private static A350DrawCapture PfdHalf(A350DrawCapture unit, int side) => A350DarkTests.CutInTwo(unit, side == 0 ? 0 : 1);

    /// <summary>A 2.0.0 unit capture's PFD, in its own coordinates (the flight captures of Task 4b: v2_pfd_cpt_flight_*).</summary>
    private static A350DrawCapture Own(string name) => A350Fixtures.OwnOf(name + ".json", "PFD")!;

    [Fact]
    public void The_captain_pfd_reads_by_area()
    {
        // Moved to the 2.0.0 ground capture (reviewed in full by A350PfdOwnTests); the 30 kt floor of the speed tape is read in
        // The_takeoff_speeds_and_the_trim_message_read_as_the_pfd_shows_them, on its 1.2.8 fixture.
        var lines = A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!);
        foreach (var l in new[]
        {
            "FMA engagement: 1 FD 2, white", "Selected speed: 100, cyan", "Altitude: 475 feet, green",
            "Selected altitude: 100, cyan", "QNH: 1013, cyan", "Radio altitude: 0, amber", "Heading: 011",
            "Speed: 30 knots or less",   // the tape rests on its 30 kt floor on the stand
        })
            Assert.Contains(l, lines);
        Assert.Contains("T.O THS FOR: 41.1 %, white", lines);
        Assert.DoesNotContain(lines, l => l.Contains("010") || l.Contains("80, green"));   // tape and drum labels
    }

    // Ready for takeoff on the stand (live 2026-10-28, PERF T.O V1 142, VR 143, V2 148): above the speed tape, off its
    // scale, the speed target (x 153, y 174: the managed V2 in magenta; a selected speed in cyan) and under it V1 in cyan
    // (x 129, y 207). The message line under the heading scale reads as one line, its red two-line OUT OF / RANGE beside
    // the white T.O THS (the trim not yet set to PERF's THS).
    [Fact(Skip = "needs a 2.0.0 capture: on the stand ready for takeoff, V1 142, VR 143 and V2 148 set on PERF T.O, the trim not yet at PERF's THS (Speed target, V1, T.O THS OUT OF RANGE)")]
    public void The_takeoff_speeds_and_the_trim_message_read_as_the_pfd_shows_them()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_takeoff_ready"), 0);
        Assert.Contains("Speed target: 148, magenta", lines);
        Assert.Contains("V1: 142, cyan", lines);
        Assert.Contains("T.O THS, white; OUT OF RANGE, red", lines);
        Assert.Contains("Speed: 30 knots or less", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("OUT OF", StringComparison.Ordinal) || l.StartsWith("RANGE", StringComparison.Ordinal));
    }

    // Out of the tape's range the selected altitude is drawn twice: the readout at the tape's top or bottom edge (x 688; y
    // 172 above, 615 below) and the tape's own symbol beyond the window (1.2.8: x 597, held at y 38 or 742; 2.0.0: x 676, where
    // the altitude puts it, far off the screen), where the tape's clip hides it. On 1.2.8 it read "Selected altitude: 40000 40000,
    // cyan" on the stand, and a bare "4000, cyan" on the downwind at OMDB descending to 4000.
    // 2.0.0 in flight (Task 4b): 10000 selected climbing from 8000 ft, 2000 selected descending through 5800 ft; the symbol at x 676, clipped.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_op_climb_start", "Selected altitude: 10000, cyan")]
    [InlineData("v2_pfd_cpt_flight_op_descent", "Selected altitude: 2000, cyan")]
    public void Out_of_range_the_selected_altitude_reads_once(string fixture, string selected)
    {
        var lines = A350Pfd.Read(Own(fixture));
        Assert.Equal(selected, Assert.Single(lines, l => l.Contains("000, cyan")));
    }

    // At the hold with the SID's 5000 ft constraint ahead (live 2026-10-28: "FMA approach: 5000, magenta"), the tape's
    // symbol is the constraint the vertical mode will level at, magenta, while the readout keeps the FCU's altitude.
    [Fact(Skip = "needs a 2.0.0 capture: at the hold with the SID's 5000 ft constraint, the altitude tape's symbol magenta beside the FCU's altitude readout")]
    public void A_magenta_altitude_symbol_reads_as_the_constraint()
    {
        var cap = Fixture("v2_pfd_cpt_takeoff_ready");
        var magenta = new A350Rgba(1, 0, 1, 1);
        var texts = cap.Texts.Select(t => t.Text == "40000" && t.LocalY < 60 ? t with { Text = "5000", Colour = magenta } : t).ToList();
        var lines = PfdOf(cap with { Texts = texts }, 0);
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("Selected altitude: 40000, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FMA approach", StringComparison.Ordinal));
    }

    // Review 2026-10-29 (critical): between the tape's visible window (y 177 to 585, ScalesBackground.png's altitude
    // column) and the held places, the symbol is drawn where the altitude puts it, hidden by the tape's clip: above,
    // inside the FMA strip; below, among the baro and the heading scale's numbers. Moved there it read "FMA approach:
    // 5000, magenta", "FMA approach: 400, cyan" (about 900 ft before every STD level-off), "Selected altitude: 40000
    // 40000", "QNH: 1013 4000" and "Selected heading: 900" (the real one dropped).
    private static A350DrawCapture Moved(A350DrawCapture cap, string text, float fromY, float toY, string? newText = null, A350Rgba? colour = null) =>
        cap with
        {
            Texts = cap.Texts.Select(t => t.Text.Trim() == text && Math.Abs(t.Y - fromY) < 1
                ? t with { Text = newText ?? t.Text, Y = toY, LocalY = t.LocalY + toY - fromY, Colour = colour ?? t.Colour } : t).ToList(),
        };

    [Theory(Skip = "needs a 2.0.0 capture: a constraint (magenta) symbol on the altitude tape beyond its clip, with the FCU's altitude out of range, on the stand")]
    [InlineData(70f)]
    [InlineData(110f)]
    [InlineData(150f)]
    public void A_hidden_constraint_above_the_tape_reads_as_the_constraint(float y)
    {
        var lines = PfdOf(Moved(Fixture("v2_pfd_cpt_takeoff_ready"), "40000", 38, y, "5000", new A350Rgba(1, 0, 1, 1)), 0);
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("Selected altitude: 40000, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FMA approach", StringComparison.Ordinal));
    }

    // 2.0.0 in flight (Task 4b): climbing through 8700 ft with 10000 selected, the tape's symbol drawn at y -62.5 (x 676, clipped).
    [Theory]
    [InlineData(100f)]
    [InlineData(150f)]
    [InlineData(170f)]
    public void A_hidden_selected_altitude_above_the_tape_reads_once(float y)
    {
        var lines = A350Pfd.Read(Moved(Own("v2_pfd_cpt_flight_op_climb"), "10000", -62.51f, y));
        Assert.Equal("Selected altitude: 10000, cyan", Assert.Single(lines, l => l.Contains("10000")));
    }

    // Climbing through FL235 in STD with FL400 selected (live 2026-10-28): the tape's own selected altitude symbol is
    // still drawn out of range, held at the screen's top ("400" at x 646, y 38: the capture as taken) inside the FMA's
    // top row, where it read as the FMA's fourth column ("FMA approach: 400, cyan"); moved, it never does either.
    [Theory(Skip = "needs a 2.0.0 capture: climbing through FL226 in STD with FL400 selected (AP1, FD, A/THR engaged), the tape symbol held at the screen's top")]
    [InlineData(38f)]
    [InlineData(60f)]
    [InlineData(90f)]
    [InlineData(120f)]
    [InlineData(160f)]
    public void A_hidden_selected_flight_level_above_the_tape_is_no_fma_column(float y)
    {
        var lines = PfdOf(Moved(Fixture("v2_pfd_cpt_climb_std_fl400"), "400", 38, y), 0);
        Assert.Equal("Selected altitude: FL 400, cyan", Assert.Single(lines, l => l.Contains("400")));
        Assert.DoesNotContain(lines, l => l.StartsWith("FMA approach", StringComparison.Ordinal));
        Assert.Equal("FMA engagement: AP1; 1 FD 2; A/THR, white", lines.Single(l => l.StartsWith("FMA engagement", StringComparison.Ordinal)));
    }

    // 2.0.0 in flight (Task 4b): descending through 4200 ft with 2000 selected, QNH 995, the tape's symbol at y 1131 (x 676, clipped).
    [Theory]
    [InlineData(600f)]
    [InlineData(657f)]
    [InlineData(700f)]
    [InlineData(730f)]
    public void A_hidden_selected_altitude_below_the_tape_stays_out_of_the_baro(float y)
    {
        var lines = A350Pfd.Read(Moved(Own("v2_pfd_cpt_flight_op_descent_4000"), "2000", 1131.32f, y));
        Assert.Equal("Selected altitude: 2000, cyan", Assert.Single(lines, l => l.Contains("2000")));
        Assert.Contains("QNH: 995, cyan", lines);
    }

    // In STD the baro shows no text, so the symbol passing it read as a baro of its own.
    [Theory(Skip = "needs a 2.0.0 capture: climbing in STD with FL400 selected below the tape, the baro box showing STD")]
    [InlineData(657f)]
    [InlineData(690f)]
    public void A_hidden_selected_flight_level_below_the_tape_is_no_baro(float y)
    {
        var cap = Moved(Moved(Moved(Fixture("v2_pfd_cpt_climb_std_fl400"), "400", 38, y), "FL", 172, 615), "400", 172, 615);
        var lines = PfdOf(cap, 0);
        Assert.Equal("Selected altitude: FL 400, cyan", Assert.Single(lines, l => l.Contains("400")));
        Assert.DoesNotContain(lines, l => l.StartsWith("Baro", StringComparison.Ordinal));
    }

    // A three-digit symbol in the heading scale's band (a flight level in STD) read as the off-scale selected heading, and
    // the heading bug on the scale (031 at 6000 ft) was dropped for it.
    // 2.0.0 in flight (Task 4b): descending through 7800 ft to 6000, heading 318 selected (its bug on the scale), the tape's symbol
    // "6000" clipped at y 1013.9 moved into the heading band as "900", and unclipped (as a capture whose clip went untracked holds
    // it): on the screen, so only the reader's own rules keep it from the selected heading.
    [Fact]
    public void A_hidden_selected_altitude_never_reads_as_the_selected_heading()
    {
        var cap = Moved(Own("v2_pfd_cpt_flight_vs_descent_2"), "6000", 1013.89f, 690, "900");
        cap = cap with { Texts = cap.Texts.Select(t => t.Text == "900" && t.Y == 690 ? t with { Clipped = false } : t).ToList() };
        var moved = Assert.Single(cap.Texts, t => t.Text == "900");
        Assert.Equal(690, moved.Y);
        Assert.False(moved.Clipped);
        var lines = A350Pfd.Read(cap);
        Assert.Contains("Selected heading: 318, cyan", lines);
        Assert.DoesNotContain(lines, l => l.Contains("900", StringComparison.Ordinal));
    }

    // Review 2026-10-29: in STD the baro box holds no text but a sprite (PFDA350Elements.png at 954, 545, 66 x 36: "STD"
    // in cyan, boxed in yellow), so the PFD read no baro at all, where QNH reads "QNH: 1013, cyan".
    [Fact(Skip = "needs a 2.0.0 capture: the captain's baro set to STD (its box) and again to QNH in the same flight")]
    public void Std_reads_as_the_baro()
    {
        Assert.Contains("Baro: STD, cyan in a yellow box", PfdOf(Fixture("v2_pfd_cpt_climb_bi614"), 0));
        var qnh = PfdOf(Fixture("v2_pfd_cpt_level6000"), 0);
        Assert.Contains("QNH: 1013, cyan", qnh);
        Assert.DoesNotContain(qnh, l => l.Contains("STD", StringComparison.Ordinal));
    }

    // Under the speed tape in the climb (live 2026-10-28, ".681" green at x 50, y 657 in STD at FL226): the Mach number,
    // which read bare.
    [Fact(Skip = "needs a 2.0.0 capture: in the climb through FL226 in STD, the Mach number drawn under the speed tape")]
    public void The_mach_number_under_the_speed_tape_reads_by_name()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_climb_std_fl400"), 0);
        Assert.Contains("Mach: 0.681, green", lines);
        Assert.DoesNotContain(".681, green", lines);
    }

    // The FMA's fourth column holds the approach capability (APPR1, LAND3 SINGLE) and, on its third row, the minimum the
    // pilot set on PERF APPR: "RADIO" white and its height cyan (the downwind at OMDB, RADIO 50). It read as part of the
    // capability ("FMA approach: APPR1, white; RADIO, white; 50, cyan").
    [Fact(Skip = "needs a 2.0.0 capture: on the downwind with APPR1 on the FMA and a RADIO 50 minimum set on PERF APPR")]
    public void The_minimum_reads_apart_from_the_approach_capability()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_ls_downwind_omdb"), 0);
        Assert.Contains("FMA approach: APPR1, white", lines);
        Assert.Contains("Minimum: RADIO 50, cyan", lines);
    }

    // Live 2026-10-28 the PFD said "Selected speed: 305, cyan" with the speed managed. The selected heading off the
    // scale is a cyan number at the scale's end, here its left end (x 192, y 690: stopped on OMDB 12L heading 121 with
    // 305 selected), inside the speed tape's band, so it was read twice: as a speed and as the heading.
    [Fact(Skip = "needs a 2.0.0 capture: stopped on a runway heading 121 with 305 selected on the FCU (the selected heading off the scale, its number at the scale's left end)")]
    public void The_off_scale_selected_heading_is_not_a_speed()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_stopped_omdb_12l"), 0);
        Assert.Contains("Selected heading: 305, cyan", lines);
        Assert.Contains("Selected speed: 100, cyan", lines);
        Assert.DoesNotContain("Selected speed: 305, cyan", lines);
    }

    [Fact]
    public void The_first_officer_pfd_reads_from_its_own_screen()
    {
        var lines = A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_fo_ground.json", "PFD")!);
        Assert.Contains("FMA engagement: 1 FD 2, white", lines);
        Assert.Contains("QNH: 1013, cyan", lines);
    }

    [Fact]
    public void A_flag_reads_with_its_colour()
    {
        var lines = A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_aligning.json", "PFD")!);
        Assert.Contains("ATT, red", lines);
    }

    [Theory]
    // The tape's own value (from a label) with the drum's tens label: the hundred comes from
    // the tape, the last two digits from the drum, above and below zero, a drum label of the next hundred ("00") included.
    [InlineData(225.7, false, 20, 396.6f, 226)]
    [InlineData(498.3, false, 0, 389.1f, 498)]       // the drum's 00 is the next hundred's
    [InlineData(87.4, false, 80, 398.3f, 87)]
    [InlineData(-329.8, true, 20, 381.0f, -330)]
    [InlineData(-50.9, true, 40, 380.0f, -51)]
    public void The_altitude_reads_the_tape_and_the_drum(double tapeValue, bool below, int tens, float tensY, int feet)
    {
        Assert.Equal(feet, A350Pfd.PfdAltitude(tapeValue, below, tens, tensY));
    }

    // Review 2026-10-29 (readers minor 12): the drum turns amber below the BARO minimum, and only green drum digits were read,
    // so the altitude went unread right there; the line now says the drum's colour, as every PFD line says its own.
    [Fact]
    public void Below_the_minimum_the_altitude_reads_amber()
    {
        // On the 2.0.0 ground capture (475 ft) with the drum's digits drawn amber.
        var ground = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        var amber = ground with
        {
            Texts = ground.Texts.Select(t => A350Rgba.NameOf(t.Colour) == "green" && t.X is >= 605 and < 676 && t.Y is >= 330 and < 460
                ? t with { Colour = A350Rgba.Of("amber") } : t).ToList(),
        };
        Assert.Contains("Altitude: 475 feet, amber", A350Pfd.Read(amber));
    }

    // Review 2026-10-29 (readers minor 14): a sim value the displays need and MSFSBA had not answered shows as 0, and a
    // baro of 0 was spoken ("QNH: 0, cyan", the ILS fixtures). No baro reads 0: it is not available.
    [Theory]
    [InlineData("v2_pfd_cpt_ground")]
    [InlineData("v2_pfd_cpt_alt_226")]
    public void A_baro_of_zero_is_not_available(string fixture)
    {
        // The baro box's digits drawn as 0, as they are before MSFSBA has answered with the sim's value.
        var cap = A350Fixtures.OwnOf(fixture + ".json", "PFD")!;
        var lines = A350Pfd.Read(cap with
        {
            Texts = cap.Texts.Select(t => t.Y is > 640 and < 680 && t.X > 640 && t.Text.All(char.IsDigit) ? t with { Text = "0" } : t).ToList(),
        });
        Assert.Contains("QNH: not available", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("QNH: 0", StringComparison.Ordinal));
    }

    // 2.0.0 in flight (Task 4b): capturing 10000 ft (the table: 9830 to 9909 ft, 1066 to 661 ft/min, heading 239.9), AP1 engaged.
    [Fact]
    public void In_the_climb_the_pfd_reads_altitude_heading_and_vertical_speed()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_alt_star_10000"));
        Assert.Contains("Altitude: 9905 feet, green", lines);
        Assert.Contains("Heading: 240", lines);
        Assert.Contains("Vertical speed: 900 feet per minute up, green", lines);
        Assert.Contains("FMA autothrust: SPEED, green", lines);
        Assert.Contains("FMA vertical: ALT CRZ*, green", lines);
        Assert.Contains("FMA lateral: HDG, green", lines);
        Assert.Contains("FMA engagement: AP1; 1 FD 2; A/THR, white", lines);
    }

    // The FMA's small capitals are lowercase letters in the PFD's font ("ap1" for AP1; live 2026-10-28 "man flx" for
    // MAN FLX): they read as the capitals the pilot sees. 2.0.0 in flight (Task 4b): level at 8000 ft, "ap1" at x 723.
    [Fact]
    public void The_fmas_small_capitals_read_as_capitals()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_level_8000"));
        Assert.Contains("FMA engagement: AP1; 1 FD 2; A/THR, white", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FMA", StringComparison.Ordinal) && l.Contains("ap1"));
    }

    // 2.0.0 in flight (Task 4b): the speed from the tape's numerals, pitch and bank from the horizon's sky and ground fills (see
    // A350PfdFlightTests); level at 8000 ft, the table 215.2 kt, 3.5 degrees nose up, bank -0.1 to 0.2.
    [Fact]
    public void Level_flight_reads_speed_pitch_and_wings_level()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_level_8000"));
        Assert.Contains("Speed: 215 knots", lines);
        Assert.Contains("Pitch: 3.5 degrees up", lines);
        Assert.Contains("Bank: wings level", lines);
    }

    // The speed tape is SpeedTape.png (75 x 2285): its 10 kt ticks are 48 1/3 px apart, 30 kt at row 2283.59 up to 500 kt
    // at row 11.75, so it moves 145 px every 30 kt. Read at 4.875 px a knot from one live pair (240.2 kt), every speed away
    // from 240 read high: the stand's 30 kt floor as 32, an approach's 140 as 141. (This theory moves the tape by the same
    // 145/30 the reader uses, so it pins the constant; the evidence for it is the texture's ticks, VFE next reading 255 at
    // four speeds, and the speed target triangles below reading whole knots.)
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(140)]
    [InlineData(300)]
    [InlineData(340)]
    public void The_speed_tape_moves_4_8_px_a_knot(int knots)
    {
        // The speed is read from the tape's numerals (4.8 px a knot, the index at y 393.3):
        // the parked capture's three numerals moved as the tape moves. A speed above the floor is not yet captured in flight.
        var ground = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        var numeral = ground.Texts.First(t => t.X is >= 90 and < 120 && t.Text == "040");
        var numerals = Enumerable.Range(0, 30).Select(i => i * 20).Select(n => (n, y: 393.3f - (n - (float)knots) * 4.8f))
            .Where(p => p.y is > 190 and < 580)
            .Select(p => numeral with { Text = p.n.ToString("000"), Y = p.y, Clipped = false });
        var moved = ground with
        {
            Texts = ground.Texts.Where(t => !(t.X is >= 90 and < 120 && t.Text.Length == 3 && t.Text.All(char.IsDigit))).Concat(numerals).ToList(),
        };
        Assert.Contains(knots == 30 ? "Speed: 30 knots or less" : $"Speed: {knots} knots", A350Pfd.Read(moved));
    }

    // Green dot, S, F and VFE next are sprites on the speed tape (PFDA350Elements.png: the green circle at 976,719, F's
    // dash and letter at 887,724, S's under it at 887,757, the amber "=" at 1001,702), each marking its speed at its
    // middle, read off the tape texture itself. One approach's F reads the same at 159 and 185 kt; VFE next reads 255
    // clean at three speeds; one flight's green dot falls as it burns fuel (217.8, 217.6, 217.4).
    // 2.0.0 in flight (Task 4b): F a green letter on the tape, the green dot a green circle, VFE next an amber "=" (A350PfdFlightTests).
    [Theory]
    [InlineData("v2_pfd_cpt_flight_trk_fpa", "Green dot: 171, green")]
    [InlineData("v2_pfd_cpt_flight_turn_left_2", "Green dot: 171, green")]
    [InlineData("v2_pfd_cpt_flight_flaps_3", "F speed: 137, green")]
    [InlineData("v2_pfd_cpt_flight_level_8000", "VFE next: 255, amber")]
    [InlineData("v2_pfd_cpt_flight_turn_left", "VFE next: 255, amber")]
    [InlineData("v2_pfd_cpt_flight_flaps_3", "VFE next: 186, amber")]
    public void The_characteristic_speeds_read_off_their_symbols(string fixture, string line)
    {
        Assert.Contains(line, A350Pfd.Read(Own(fixture)));
    }

    // The tape shows y 180 to 585 (ScalesBackground.png's speed window, about 42 kt either way): a symbol drawn outside it
    // is clipped, or parked at y 139.5 or 623.5 with no value at all (VFE next with flaps FULL reads "101" at 151 kt; there
    // is no next configuration). A sighted pilot sees none of them, so none is read (review 2026-10-29).
    // 2.0.0 in flight (Task 4b): F and S clipped below the tape, the green dot drawn past its foot, VFE next not drawn with flaps FULL,
    // and VFE next 255 just above the tape's top at 212 kt (its middle at y 177, the window from 180).
    [Theory]
    [InlineData("v2_pfd_cpt_flight_trk_fpa", "VFE next")]         // just above the top
    [InlineData("v2_pfd_cpt_flight_flaps_2", "F speed")]          // clipped below
    [InlineData("v2_pfd_cpt_flight_flaps_1", "S speed")]          // clipped below
    [InlineData("v2_pfd_cpt_flight_level_8000", "Green dot")]     // past the tape's foot
    [InlineData("v2_pfd_cpt_flight_flaps_full", "VFE next")]      // flaps FULL: none
    public void A_symbol_off_the_visible_tape_is_not_read(string fixture, string symbol)
    {
        Assert.DoesNotContain(A350Pfd.Read(Own(fixture)), l => l.StartsWith(symbol + ":", StringComparison.Ordinal));
    }

    // The speed target triangle (atlas 957,748) marks the FCU's whole-knot target, so it calibrates the tape apart from the
    // reader's own numbers: every one in the captures reads within 0.15 kt of a whole knot. On the scale it is read as the
    // pilot sees it, cyan selected, magenta managed; off the scale the aircraft writes the target as a number instead.
    // 2.0.0 in flight (Task 4b): the selected speed's triangle, cyan (the FCU's 215 and the approach's 195 to 145). The managed target
    // (magenta) is not captured on 2.0.0: its rows wait below.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_level_8000", 215, "Selected speed: 215, cyan")]
    [InlineData("v2_pfd_cpt_flight_turn_left", 215, "Selected speed: 215, cyan")]
    [InlineData("v2_pfd_cpt_flight_flaps_1", 195, "Selected speed: 195, cyan")]
    [InlineData("v2_pfd_cpt_flight_flaps_3", 160, "Selected speed: 160, cyan")]
    [InlineData("v2_pfd_cpt_flight_flaps_full", 145, "Selected speed: 145, cyan")]
    public void The_speed_target_reads_its_whole_knot_off_the_tape(string fixture, int target, string line)
    {
        // The knots column pins the target the triangle must read.
        var lines = A350Pfd.Read(Own(fixture));
        Assert.Contains(line, lines);
        Assert.Contains(target.ToString(System.Globalization.CultureInfo.InvariantCulture), line);
        Assert.Single(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal) || l.StartsWith("Speed target", StringComparison.Ordinal));
    }

    [Theory(Skip = "needs a 2.0.0 capture: in flight with the managed speed target (magenta) on the speed tape")]
    [InlineData("v2_pfd_cpt_climb_bi614", 300, "Speed target: 300, magenta")]
    [InlineData("v2_pfd_cpt_ls_downwind_omdb", 210, "Speed target: 210, magenta")]
    public void The_managed_speed_target_reads_its_whole_knot_off_the_tape(string fixture, int target, string line) =>
        The_speed_target_reads_its_whole_knot_off_the_tape(fixture, target, line);

    // 2.0.0 in flight (Task 4b): in the left turn at 213 kt the green dot, VFE next and the selected speed's triangle are all on the tape.
    [Fact]
    public void The_tape_symbols_read_the_same_whatever_the_culture()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_turn_left_2"));
            Assert.Contains("Green dot: 171, green", lines);
            Assert.Contains("VFE next: 255, amber", lines);
            Assert.Contains("Selected speed: 215, cyan", lines);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact(Skip = "needs a 2.0.0 capture: on the approach in configuration 1 with the S speed symbol drawn on the speed tape")]
    public void S_reads_off_its_own_sprite()
    {
        // Not yet seen drawn (configuration 1): the atlas holds it under F, its dash at the same height in its box.
        var approach = Fixture("v2_pfd_cpt_ils_above");
        var lines = PfdOf(approach with
        {
            Shapes = approach.Shapes!.Select(s => s.Image > 1 && Math.Abs(s.X0 - s.PatternX - 887) < 1.5f
                && Math.Abs(s.Y0 - s.PatternY - 724) < 1.5f ? s with { PatternY = s.PatternY - 33 } : s).ToList(),
        }, 0);
        Assert.Contains("S speed: 137, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("F speed", StringComparison.Ordinal));
    }

    [Fact]
    public void On_the_stand_the_tape_shows_none_of_them()
    {
        Assert.DoesNotContain(A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!),
            l => l.StartsWith("Green dot", StringComparison.Ordinal) || l.StartsWith("S speed", StringComparison.Ordinal)
                || l.StartsWith("F speed", StringComparison.Ordinal));
    }

    // The EFIS draws its ND, then its PFD (live, both sides); an ND map label can land on the PFD's half (the
    // display clips it), so each display reads only its own part of the draw.
    [Fact]
    public void An_nd_map_label_never_reads_on_the_pfd()
    {
        var cap = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        var nd = new DrawnText("MTL", 1500, 300, 1500, 300, 1, new A350Rgba(0.4f, 0.86f, 1, 1));
        var texts = cap.Texts.ToList();
        texts.Insert(1, nd);
        var lines = A350Pfd.Read(cap with { Texts = texts });
        Assert.DoesNotContain(lines, l => l.Contains("MTL"));
        Assert.Contains("Heading: 011", lines);
    }

    // The localizer and glideslope deviation on 2.0.0: A350PfdDeviationTests (plan v2-04 Task F5, on the captures at the EDDB 06R
    // threshold and on the final approach).

    // The ILS 12L at OMDB from the downwind (live 2026-10-28, LS on, LOC not armed, heading about 300): the LS
    // block reads ident, frequency and DME as at VCBI ("The ILS identifier, frequency, and distance (DME) is
    // indicated on the lower left of the PFD", manual p. 120), and the course pointer, off the heading scale,
    // is a magenta number at the scale's left end. None of it is a speed: the speed tape's loop once took the
    // frequency's "10", the course and the cyan "nm".
    [Fact(Skip = "needs a 2.0.0 capture: on the downwind to the ILS 12L with LS on and LOC not armed, heading about 300 (the LS block, the course off the heading scale, the speed target managed 210)")]
    public void The_ls_block_and_an_off_scale_course_read_as_themselves()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_ls_downwind_omdb"), 0);
        Assert.Contains("LS: IDBL 110.10, 3.0 NM, magenta", lines);
        Assert.Contains("LS course: 119, magenta", lines);
        // The magenta course is no speed target; the managed target here is the triangle's, 210.
        Assert.DoesNotContain(lines, l => (l.StartsWith("Speed target") || l.StartsWith("Selected speed")) && l.Contains("119"));
        Assert.Contains("Speed target: 210, magenta", lines);
    }

    // Before its ident decodes the block shows the frequency and DME alone: still the LS block.
    [Fact(Skip = "needs a 2.0.0 capture: on the downwind to the ILS 12L with LS on, the LS block showing its frequency and DME")]
    public void The_ls_block_reads_before_its_ident_is_drawn()
    {
        var cap = Fixture("v2_pfd_cpt_ls_downwind_omdb");
        var lines = PfdOf(cap with { Texts = cap.Texts.Where(t => t.Text != "IDBL").ToList() }, 0);
        Assert.Contains("LS: 110.10, 3.0 NM, magenta", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("110."));
    }

    // Live on the arrival to OMDB (2026-10-30): far out the ident's row holds the frequency too, "LS: 110.10 110.10, 9.6 NM".
    [Fact(Skip = "needs a 2.0.0 capture: on the arrival to the ILS 12L 9.6 NM out with LS on, the frequency drawn in the ident's row")]
    public void A_frequency_in_the_idents_row_reads_once()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_ls_rose_ils2"), 0);
        Assert.Contains("LS: 110.10, 9.6 NM, magenta", lines);
    }

    // Review 2026-10-28 (minor 9): the block's rows were taken in order, the ident by being all letters, so an ident with
    // digits (an FLS or GLS one) shifted every row: "LS: R22, 110.10 NM". Each row has its own line: ident at y 689,
    // frequency at 717, DME at 745.
    [Fact(Skip = "needs a 2.0.0 capture: on the downwind to the ILS 12L with LS on, the LS block with its ident, frequency and DME")]
    public void An_ident_with_digits_keeps_the_ls_blocks_rows_in_place()
    {
        var cap = Fixture("v2_pfd_cpt_ls_downwind_omdb");
        var lines = PfdOf(cap with { Texts = cap.Texts.Select(t => t.Text == "IDBL" ? t with { Text = "R22" } : t).ToList() }, 0);
        Assert.Contains("LS: R22 110.10, 3.0 NM, magenta", lines);
    }

    // Review 2026-10-29 (minors 4 and 5): a magenta text in the LS block's area but on none of its three lines, and a cyan
    // number in the PFD's lower right outside the held selected-altitude symbol's place, were taken and never read.
    [Fact(Skip = "needs a 2.0.0 capture: on the downwind to the ILS 12L with LS on and 4000 selected (the LS block and a selected altitude to keep beside the added texts)")]
    public void No_text_near_the_ls_block_or_the_altitude_tape_is_dropped_silently()
    {
        var cap = Fixture("v2_pfd_cpt_ls_downwind_omdb");
        var texts = cap.Texts.ToList();
        texts.Add(new DrawnText("XYZ", 37, 703, 37, 703, 1, new A350Rgba(1, 0.467f, 0.914f, 1)));
        texts.Add(new DrawnText("25", 690, 760, 690, 760, 1, new A350Rgba(0, 1, 1, 1)));
        var lines = PfdOf(cap with { Texts = texts }, 0);
        Assert.Contains(lines, l => l.Contains("XYZ", StringComparison.Ordinal));
        Assert.Contains("25, cyan", lines);
        Assert.Contains("LS: IDBL 110.10, 3.0 NM, magenta", lines);
        Assert.Contains("Selected altitude: 4000, cyan", lines);
    }

    [Fact]
    public void Without_ls_there_is_no_deviation_line()
    {
        Assert.DoesNotContain(A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!), l => l.StartsWith("Localizer") || l.StartsWith("Glideslope"));
    }

    // The heading scale's sprites (PFDA350Elements.png, by atlas place): the selected heading bug (shown in HDG,
    // gone in LOC) and the track diamond; a target off the scale is a cyan number beside it instead (the bug
    // waits at the scale's edge). The flap indication at the bottom: "S" and "F" labels and the configuration,
    // cyan while moving, green once there.
    // 2.0.0 in flight (Task 4b): the selected heading's bug read on the scale (A350PfdFlightTests has every capture), level and in
    // the turn back from 270 to 240.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_hdg_mode", "Selected heading: 284, cyan")]
    [InlineData("v2_pfd_cpt_flight_level_10000", "Selected heading: 240, cyan")]
    [InlineData("v2_pfd_cpt_flight_turn_left_2", "Selected heading: 240, cyan")]
    public void The_heading_scale_reads_the_selected_heading(string fixture, string selected)
    {
        var lines = A350Pfd.Read(Own(fixture));
        Assert.Contains(selected, lines);
        Assert.Single(lines, l => l.StartsWith("Selected heading", StringComparison.Ordinal));
    }

    [Theory(Skip = "needs: the track diamond read (the green diamond on the heading scale, a stroke 15.6 x 20.5 at y 697.75, shown by every v2_pfd_*_flight_* capture); no track truth was recorded")]
    [InlineData("v2_pfd_cpt_level6000", "Selected heading: 031, cyan", "Track: 034, green")]
    [InlineData("v2_pfd_cpt_climb", "Selected heading: 031, cyan", "Track: 033, green")]
    [InlineData("v2_pfd_cpt_turn_left", "Selected heading: 330, cyan", "Track: 024, green")]
    public void The_heading_scale_reads_the_selected_heading_and_track(string fixture, string selected, string track)
    {
        var lines = PfdOf(Fixture(fixture), 0);
        Assert.Contains(selected, lines);
        Assert.Contains(track, lines);
        Assert.DoesNotContain("330, cyan", lines);
    }

    [Fact(Skip = "needs a 2.0.0 capture: on the ILS approach with LOC engaged (no selected heading bug), the track diamond, flaps 3 drawn at the bottom")]
    public void In_loc_there_is_no_selected_heading_and_the_flaps_read_their_configuration()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_ils_below"), 0);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected heading"));
        Assert.Contains("Track: 037, green", lines);
        Assert.Contains("Flaps: 3, cyan", lines);
        Assert.DoesNotContain(lines, l => l is "S, white" or "F, white" or "3, cyan");
    }

    // Live near 2200 ft the altitude tape's "015" label passed through the baro's area and read as
    // "QNH: 015, white; ...": a tape label is never part of the baro.
    [Fact]
    public void A_tape_label_never_reads_as_the_baro()
    {
        var cap = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        var texts = cap.Texts.ToList();
        texts.Add(new DrawnText("015", 595, 657, 595, 657, 1, new A350Rgba(1, 1, 1, 1)));
        var lines = A350Pfd.Read(cap with { Texts = texts });
        Assert.Contains(lines, l => l.StartsWith("QNH: "));
        Assert.DoesNotContain(lines, l => l.Contains("015"));
    }

    // 2.0.0 in flight (Task 4b): the left turn at 8000 ft, the table 14.8 to 22.2 degrees left, 215.0 kt, 3.6 nose up.
    [Fact]
    public void A_turn_reads_its_bank()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_turn_left"));
        Assert.Contains("Bank: 19 degrees left", lines);
        Assert.Contains("Speed: 215 knots", lines);
        Assert.Contains(lines, l => l.StartsWith("Pitch: 3."));
    }
    // Final review 2026-10-30: the PFD's altitude was formatted in the PC's culture, so below sea level (EHAM, about -11 ft)
    // sv-SE wrote U+2212. The tape's label 000 at the window and the drum's tens 20 about 31 ft above it read -11 ft.
    [Fact]
    public void An_altitude_below_sea_level_reads_with_a_plain_minus_in_any_culture()
    {
        // On the 2.0.0 capture at -330 ft (its NEG drawn): a plain hyphen-minus as 1.2.8 and the HUD and the standby display write one.
        var below = A350Fixtures.OwnOf("v2_pfd_cpt_alt_m330.json", "PFD")!;
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("sv-SE");
            Assert.Contains("Altitude: -330 feet, green", A350Pfd.Read(below));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }
    // METRIC ALT on (live 2026-10-30 at VCBI, the field 81 ft): the selected altitude in meters above the altitude tape ("30M",
    // cyan; "1520M" with the FCU at 5000 ft) and the altitude in meters in the box under it ("20", green), read by name, where
    // they read "30M, cyan" and "20, green" as left over.
    [Fact(Skip = "needs a 2.0.0 capture: on the stand with METRIC ALT on and 100 ft selected (the meters boxes above and under the altitude tape)")]
    public void Metric_altitude_boxes_are_read_by_name()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_metric_alt"), 0);
        Assert.Contains("Selected altitude: 100, cyan", lines);
        Assert.Contains("Selected altitude in meters: 30, cyan", lines);
        Assert.Contains("Altitude: 81 feet, green", lines);
        Assert.Contains("Altitude in meters: 20, green", lines);
        Assert.DoesNotContain(lines, l => l.Contains("30M") || l == "20, green");
        Assert.True(lines.ToList().IndexOf("Selected altitude in meters: 30, cyan") == lines.ToList().IndexOf("Selected altitude: 100, cyan") + 1);
        Assert.True(lines.ToList().IndexOf("Altitude in meters: 20, green") == lines.ToList().IndexOf("Altitude: 81 feet, green") + 1);
    }

    // Plan 07 Task 5, on 1.2.8 (live 2026-11-02, descending through 4,900 ft to 2,500 on the approach): METRIC ALT on, the PFD said
    // "Selected altitude in metres: 760" and "Altitude in metres" (meters since plan v2-04 Task F5) beside the feet; pressed off, no metric line at all. The captures
    // are the standalone draw's (no speed tape: its sim asks answer with defaults), which the altitude side does not need.
    [Fact(Skip = "needs a 2.0.0 capture: descending through 4900 ft to 2500 on the approach with METRIC ALT on (the meters boxes)")]
    public void Metric_altitude_reads_on_1_2_8_with_metric_alt_on()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_metric_on"), 0);
        Assert.Contains("Selected altitude in meters: 760, cyan", lines);
        Assert.Contains(lines, l => l.StartsWith("Altitude in meters: ", StringComparison.Ordinal) && l.EndsWith(", green", StringComparison.Ordinal));
    }

    // Plan 07 Task 1, live 2026-11-02 on 1.2.8: the OIS's time compression
    // at 2X in the FL200 cruise and its pause at the top of descent each read as the PFD draws them, in red.
    [Theory(Skip = "needs a 2.0.0 capture: in the FL200 cruise at sim rate 2X, and paused at the top of descent (the PFD's red SIM RATE and SIM PAUSED lines)")]
    [InlineData("v2_pfd_cpt_cruise_sim_rate", "SIM RATE: 2X, red")]
    [InlineData("v2_pfd_cpt_sim_paused", "SIM PAUSED, red")]
    public void The_sim_rate_and_pause_lines_read_as_drawn(string fixture, string line) =>
        Assert.Contains(line, PfdOf(Fixture(fixture), 0));

    // Clean at FL100, green dot 172: at 212 kt (40 kt below) the tape draws it inside its window and it reads; at 221 kt (49 kt below)
    // it is drawn past the tape's foot (y 610) and stays unread, as the sighted pilot does not see it. The green "=" at atlas 1001,723 is
    // drawn at the tape's top (102, 135) at every speed from 212 to 275 kt: it marks no speed, and no line reads it.
    // 2.0.0 in flight (Task 4b): clean near FL100, green dot 171: at 212 kt (trk_fpa) inside the window, at 215 kt (level_10000) past
    // its foot. 2.0.0 draws VFE next as an amber "=" shape, no text: no line holds an "=".
    [Fact]
    public void Green_dot_reads_inside_the_tape_and_not_past_its_foot()
    {
        Assert.Contains("Green dot: 171, green", A350Pfd.Read(Own("v2_pfd_cpt_flight_trk_fpa")));
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_flight_level_10000")), l => l.StartsWith("Green dot", StringComparison.Ordinal));
        foreach (var fixture in new[] { "v2_pfd_cpt_flight_level_10000", "v2_pfd_cpt_flight_trk_fpa", "v2_pfd_cpt_flight_turn_left_2" })
            Assert.DoesNotContain(A350Pfd.Read(Own(fixture)), l => l.Contains('='));
    }

    // 2.0.0 in flight (Task 4b): descending through 5800 ft with METRIC ALT off and 2000 selected.
    [Fact]
    public void A_metric_altitude_box_is_never_said_with_metric_alt_off()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_flight_op_descent"));
        Assert.DoesNotContain(lines, l => l.Contains("meters", StringComparison.Ordinal) || l.Contains("metres", StringComparison.Ordinal));
        Assert.Contains("Selected altitude: 2000, cyan", lines);
    }

    // Review 2026-10-30: the tape's altitude symbol held at the screen's top is clipped too, but a magenta one is the
    // constraint the vertical mode levels at, which no readout shows (the 2026-10-28 hold at the SID's 5000): read as it
    // was before the clip was tracked. The clip-tracked capture with its held symbol as that constraint.
    [Fact(Skip = "needs a 2.0.0 capture: landed after an autoland (LAND3 DUAL on the FMA) with the held selected altitude beyond the tape's clip")]
    public void A_held_constraint_beyond_the_clip_still_reads()
    {
        var cap = A350Fixtures.Capture("v2_pfd_cpt_omdb_landed_clipped.json");
        var magenta = new A350Rgba(1, 0, 1, 1);
        cap = cap with { Texts = cap.Texts.Select(t => t.Clipped && t.Text == "3000" ? t with { Text = "5000", Colour = magenta } : t).ToList() };
        var lines = PfdOf(cap, 0);
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("FMA approach: LAND3; DUAL, white", lines);
    }

    // Landed at OMDB after an autoland (live 2026-10-30): the PFD clips its altitude tape, and
    // the tape's labels ("010" at y 50) and the selected altitude held at the screen's top ("3000", white, y 38) are drawn
    // beyond the clip, in the FMA strip over its fourth column. On final the column was re-read four times in 15 s as the
    // labels scrolled ("LAND3; DUAL; 3000", "LAND3 3000; DUAL"...). A text drawn outside the clip is not on the screen.
    [Fact(Skip = "needs a 2.0.0 capture: landed after an autoland (LAND3 DUAL on the FMA, 3000 selected, the APs off) with the tape's labels and the held altitude beyond the clip")]
    public void Texts_drawn_outside_the_clip_are_not_read()
    {
        var cap = A350Fixtures.Capture("v2_pfd_cpt_omdb_landed_clipped.json");
        Assert.Contains(cap.Texts, t => t.Clipped && t.Text == "3000");
        var lines = PfdOf(cap, 0);
        Assert.Contains("FMA approach: LAND3; DUAL, white", lines);
        // The selected altitude's readout above the tape (x 688, y 172) is on the screen: white here, after the autoland.
        Assert.Contains("Selected altitude: 3000, white", lines);
        Assert.Single(lines, l => l.Contains("3000"));
        Assert.DoesNotContain(lines, l => l.Contains("010"));
    }

    // Alternate law (1.2.8, 2026-11-03, the OIS's STABILIZER FAULT on the stand): the protections' green marks become amber
    // crosses, an "X" each at the two pitch limits and the two bank limits (x 163 to 538, y 145 to 499 on this capture). They
    // were read as three "X X, amber" lines among the flags and said as one, "X X, amber", beside the ECAM's own
    // F/CTL ALTN LAW (PROT LOST).
    [Fact(Skip = "needs a 2.0.0 capture: in alternate law (the OIS's STABILIZER FAULT on the stand) with the amber protection crosses drawn (Protections: lost, then Bank)")]
    public void Alternate_laws_crosses_read_as_protections_lost_and_are_no_flag()
    {
        var read = PartsOf(Fixture("v2_pfd_cpt_altn_law"), 0);
        Assert.Contains("Protections: lost, amber", read.Lines);
        Assert.DoesNotContain(read.Lines, l => l.StartsWith("X", StringComparison.Ordinal));
        Assert.DoesNotContain(read.Rest, l => l.Contains("Protections"));
        Assert.True(read.Lines.ToList().IndexOf("Protections: lost, amber") == read.Lines.ToList().IndexOf("Bank: wings level") + 1);
    }

    // The automatic emergency descent (1.2.8, 2026-11-03, the OIS's DEPRESSURISATION at FL310): the PFD's red message on two lines at the
    // attitude's centre (x 359), "AUTO EMER DES" over "ENGAGED" 30 px under it (over "IN 12 S" while it counted down). They were said
    // apart, the second line on the old flags row whatever the message's own row said.
    [Fact(Skip = "needs a 2.0.0 capture: the automatic emergency descent at FL310 (AUTO EMER DES over ENGAGED in red at the attitude's centre)")]
    public void A_two_line_message_at_the_pfds_centre_reads_as_one()
    {
        var read = PartsOf(Fixture("v2_pfd_cpt_auto_emer_des_engaged"), 0);
        Assert.Contains("AUTO EMER DES ENGAGED, red", read.Rest);
        Assert.DoesNotContain(read.Rest, l => l is "ENGAGED, red" or "AUTO EMER DES, red");
    }

    [Fact]
    public void Normal_law_reads_no_protections_line()
    {
        Assert.DoesNotContain(A350Pfd.Read(A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!), l => l.StartsWith("Protections", StringComparison.Ordinal));
    }

    // The PFD's lower part (manual p. 62: slat/flap, gear, speed brake, parking brake, pitch trim, messages), live on the stand
    // 2026-11-03 (1.2.8, engines running): the parking brake and the speed brake are sprites, no text. Set, the parking brake is a
    // 178 x 29 sprite from atlas 252,11 at x 51, y 981; the speed brake out (half), a 25 x 26 one from atlas 653,80 beside the flaps.
    [Fact]
    public void The_parking_brake_reads_from_its_memo()
    {
        // 2.0.0 draws the memo "PARK BRK" (green, bottom left) while the brake is set: the ground capture has it; with the brake
        // released the memo is not drawn (the memo's text removed from the capture: the flags captures draw none either).
        var set = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        Assert.Contains("Parking brake: on", A350Pfd.Read(set));
        var released = set with { Texts = set.Texts.Where(t => !t.Text.StartsWith("PARK", StringComparison.Ordinal)).ToList() };
        Assert.DoesNotContain(A350Pfd.Read(released), l => l.StartsWith("Parking brake", StringComparison.Ordinal));
    }

    [Fact(Skip = "needs a 2.0.0 capture: on the stand with the engines running and the speed brake half out beside the flaps indication")]
    public void The_speed_brake_reads_from_its_sprite()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_speed_brake_half"), 0).ToList();
        Assert.Contains("Speed brake: extended", lines);
        Assert.True(lines.IndexOf("Speed brake: extended") == lines.FindIndex(l => l.StartsWith("Flaps", StringComparison.Ordinal)) + 1);
        Assert.DoesNotContain(PfdOf(Fixture("v2_pfd_cpt_ground"), 0), l => l.StartsWith("Speed brake", StringComparison.Ordinal));
    }

    // Live 2026-11-16 (OMDB to OTHH): the PFD read "Speed brake: extended" on the runway with the ground spoilers only armed. The
    // spoiler symbol (atlas 653,80) is drawn for both; a green bar under it tells them apart: armed, a fixed bar below the symbol
    // (y 920 to 928.5); extended, a bar whose top rises into it with the deflection (quarter 908, half 905, full 902, on the stand;
    // half 897 with the engines running). Neither armed nor out, neither is drawn.
    [Theory(Skip = "needs a 2.0.0 capture: on the runway with the ground spoilers armed, and with the speed brake a quarter, half and fully out (the spoiler symbol and its bar)")]
    [InlineData("v2_pfd_cpt_spoilers_armed", "Ground spoilers: armed")]
    [InlineData("v2_pfd_cpt_speedbrake_quarter", "Speed brake: extended")]
    [InlineData("v2_pfd_cpt_speedbrake_full", "Speed brake: extended")]
    [InlineData("v2_pfd_cpt_speedbrake_half_cruise", "Speed brake: extended")]
    [InlineData("v2_pfd_cpt_speed_brake_half", "Speed brake: extended")]
    public void Armed_ground_spoilers_read_apart_from_an_extended_speed_brake(string fixture, string expected)
    {
        var lines = PfdOf(Fixture(fixture), 0);
        Assert.Contains(expected, lines);
        Assert.Single(lines, l => l.StartsWith("Speed brake", StringComparison.Ordinal) || l.StartsWith("Ground spoilers", StringComparison.Ordinal));
        Assert.DoesNotContain(PfdOf(Fixture("v2_pfd_cpt_spoilers_none"), 0),
            l => l.StartsWith("Speed brake", StringComparison.Ordinal) || l.StartsWith("Ground spoilers", StringComparison.Ordinal));
    }

    // Plan 24, the flight of 2026-11-03: the speed tape's caution strips (CautionTapes.png), each read at its end: VMAX's red barber
    // pole at its lower end (340 kt clean at 335 kt), VLS's amber strip, V alpha prot's amber barber pole and V alpha max's red strip at
    // their upper ends (flaps 3 on the approach; clean at 150 kt just after the in-air start). A strip parked outside the tape's window
    // is off the scale: VMAX on the approach (VFE 3 about 54 kt above), VLS and the alphas in the cruise.
    [Theory(Skip = "needs: the amber VLS strip read (drawn on v2_pfd_cpt_flight_flaps_3 and flaps_full; no VLS truth was recorded) and a capture near VMAX")]
    [InlineData("v2_pfd_cpt_approach_vls", new[] { "VLS: 119, amber", "V alpha prot: 102, amber", "V alpha max: 93, red" })]
    [InlineData("v2_pfd_cpt_slow_alpha", new[] { "VLS: 143, amber", "V alpha prot: 125, amber", "V alpha max: 116, red" })]
    [InlineData("v2_pfd_cpt_cruise_vmax", new[] { "VMAX: 340, red" })]
    public void The_speed_tape_says_its_caution_strips_where_it_shows_them(string fixture, string[] said)
    {
        var lines = PfdOf(Fixture(fixture), 0);
        foreach (var line in said)
            Assert.Contains(line, lines);
        Assert.Equal(said.Length, lines.Count(l => l.StartsWith("VLS:", StringComparison.Ordinal) || l.StartsWith("VMAX:", StringComparison.Ordinal)
            || l.StartsWith("V alpha", StringComparison.Ordinal)));
    }

    // Plan 24, the flight of 2026-11-03: the PFD's symbols that are sprites, each named from where and when it was drawn and the
    // manual's lower PFD ("slat/flap, gear and speed brake configuration, parking brake, pitch trim"): on the stand the LS course pin
    // on the heading scale (ILS 04, 7 px a degree from the index), the sidestick order's cross at its centre, the gear's hatched
    // triangle, the take-off trim pointer in its band.
    [Fact(Skip = "needs a 2.0.0 capture: on the stand with LS on (ILS 04 course 040), the sidestick centred, the gear down and the take-off trim in its band (LS course pin, Sidestick order, Landing gear, Pitch trim)")]
    public void On_the_stand_it_reads_the_ls_course_sidestick_gear_and_trim()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_stand_ls_course"), 0);
        Assert.Contains("LS course: 040, magenta", lines);
        Assert.Contains("Sidestick order: centred, white", lines);
        Assert.Contains("Landing gear: down and locked, green", lines);
        Assert.Contains("Pitch trim: in the take-off range, green", lines);
    }

    // After landing: the yaw bar of the roll-out, the trim pointer turned amber out of its band (the CG at 41.0 amber).
    [Fact(Skip = "needs a 2.0.0 capture: after landing in the roll-out with the yaw bar drawn and the trim pointer out of its band (CG 41.0 amber)")]
    public void After_landing_it_reads_the_yaw_bar_and_the_trim_out_of_range()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_rollout_trim"), 0);
        Assert.Contains("Yaw bar: centred, green", lines);
        Assert.Contains("Pitch trim: out of the take-off range, amber", lines);
        Assert.DoesNotContain("Pitch trim: in the take-off range, green", lines);
    }

    // In the flare at 248 ft: the tail strike pitch limit, and the speed trend, a yellow line from the tape's index (y 383.5) to the
    // speed in 10 s, its head turned up when accelerating; the short-term managed speed, a magenta dot (the manual's words).
    [Theory(Skip = "needs a 2.0.0 capture: in the flare at 248 ft decelerating, and accelerating at low speed in the slow alpha (the yellow speed trend line from the tape's index)")]
    [InlineData("v2_pfd_cpt_flare_tailstrike", "Speed trend: decreasing to 120 knots, yellow")]
    [InlineData("v2_pfd_cpt_decel_trend", "Speed trend: decreasing to 169 knots, yellow")]
    [InlineData("v2_pfd_cpt_slow_alpha", "Speed trend: increasing to 159 knots, yellow")]
    public void It_reads_the_speed_trend_to_its_tip(string fixture, string trend) =>
        Assert.Contains(trend, PfdOf(Fixture(fixture), 0));

    [Fact(Skip = "needs a 2.0.0 capture: in the flare at 248 ft (tail strike pitch limit), decelerating with the short-term managed speed dot and the LS course off the heading scale")]
    public void It_reads_the_tail_strike_limit_the_managed_dot_and_a_course_off_the_scale()
    {
        Assert.Contains("Tail strike pitch limit, amber", PfdOf(Fixture("v2_pfd_cpt_flare_tailstrike"), 0));
        var decel = PfdOf(Fixture("v2_pfd_cpt_decel_trend"), 0);
        Assert.Contains("Short-term managed speed: 170, magenta", decel);
        Assert.Contains("LS course: off the scale left, magenta", decel);
        Assert.Contains("LS course: off the scale left, magenta", PfdOf(Fixture("v2_pfd_cpt_cruise_vmax"), 0));
    }

    // With the LS block shown the course's value is drawn beside the pin as well (read as "LS course: 040"): said once.
    [Fact(Skip = "needs a 2.0.0 capture: with the LS block shown and the LS course pin on the heading scale at 040 (the course's value drawn beside the pin)")]
    public void The_ls_course_is_said_once_when_its_value_is_drawn()
    {
        var lines = PfdOf(Fixture("v2_pfd_cpt_slow_alpha"), 0);
        Assert.Equal("LS course: 040, magenta", Assert.Single(lines, l => l.StartsWith("LS course:", StringComparison.Ordinal)));
    }

    // Plan 24: the flight director's bars are plain green fills, the roll bar upright through x 359 and the pitch bar across y 382 when
    // centred; a bar off its centre is the command (8.61 px a degree of pitch, the ladder's). The emergency descent's pitch bar 11 px low;
    // LOC capture's roll bar 12 px left; level at 10,000 ft both centred.
    [Theory(Skip = "needs a 2.0.0 capture: in flight with the flight directors on: level at 10,000 ft (centred), in the emergency descent (pitch bar low) and at LOC capture (roll bar left)")]
    [InlineData("v2_pfd_cpt_emer_des_fd", "Flight director: pitch 1.3 degrees down, green")]
    [InlineData("v2_pfd_cpt_loc_capture_fd", "Flight director: roll left, green")]
    [InlineData("v2_pfd_cpt_level_fd", "Flight director: centred, green")]
    public void It_reads_the_flight_directors_command(string fixture, string fd) =>
        Assert.Contains(fd, PfdOf(Fixture(fixture), 0));

    // The slip index, the trapezoid under the roll pointer, both turned with the bank: found however turned, its offset across the pointer.
    [Theory(Skip = "needs a 2.0.0 capture: in flight level, and in a turn, with the slip index under the roll pointer (Slip index)")]
    [InlineData("v2_pfd_cpt_level_fd")]
    [InlineData("v2_pfd_cpt_turn_slip")]
    public void It_reads_the_slip_index_level_and_in_a_turn(string fixture) =>
        Assert.Contains("Slip index: centred, yellow", PfdOf(Fixture(fixture), 0));

    // Plan 24: the linear deviation, a green dot beside the altitude tape at the altitude of the computed vertical profile (from the top
    // of descent to the MAP); level at 5,000 ft on the approach the profile ran below: the dot 78.5 px under the window (0.35 px a
    // foot), then cut to its upper half at the tape's foot: off the scale; at the tape's top after the emergency descent, below the profile.
    [Theory(Skip = "needs a 2.0.0 capture: level at 5,000 ft on the approach below the vertical profile (a green dot beside the altitude tape), at its foot, and after the emergency descent (Linear deviation)")]
    [InlineData("v2_pfd_cpt_approach_vls", "Linear deviation: 220 feet above the profile, green")]
    [InlineData("v2_pfd_cpt_approach_vdev", "Linear deviation: off the scale, above the profile, green")]
    [InlineData("v2_pfd_cpt_descent_vdev_off", "Linear deviation: off the scale, below the profile, green")]
    public void It_reads_the_linear_deviation(string fixture, string deviation) =>
        Assert.Contains(deviation, PfdOf(Fixture(fixture), 0));
}
