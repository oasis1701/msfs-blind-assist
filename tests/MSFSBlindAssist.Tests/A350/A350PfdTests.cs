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
    // 2.0.0 on the stand at OMDB (2026-12-24): V2 148 and V1 138 set, the speed brake out, the trim's own message white.
    [Fact]
    public void The_takeoff_speeds_and_the_trim_message_read_as_the_pfd_shows_them()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_spoilers_half"));
        Assert.Contains("Speed target: 148, magenta", lines);
        Assert.Contains("V1: 138, cyan", lines);
        Assert.Contains("T.O THS FOR: 41.1 %, white", lines);
        Assert.Contains("Speed: 30 knots or less", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("THS", StringComparison.Ordinal) || l.Contains("41.1", StringComparison.Ordinal));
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
    // 2.0.0 on the take-off roll at OMDB with 4000 selected: the symbol, clipped far above the tape, drawn as a constraint of 5000.
    // 2.0.0 on the take-off roll at OMDB with 4000 selected (the readout above the tape): the symbol drawn on the tape as a constraint of 5000.
    [Fact]
    public void A_magenta_altitude_symbol_reads_as_the_constraint()
    {
        var cap = Moved(Own("v2_unit_inner_left_flight1_038"), "4000", -996.46f, 300, "5000", new A350Rgba(1, 0, 1, 1));
        var lines = A350Pfd.Read(cap with { Texts = cap.Texts.Select(t => t.Text == "5000" ? t with { Clipped = false } : t).ToList() });
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("Selected altitude: 4000, cyan", lines);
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

    [Theory]
    [InlineData(70f)]
    [InlineData(110f)]
    [InlineData(150f)]
    public void A_hidden_constraint_above_the_tape_reads_as_the_constraint(float y)
    {
        var lines = A350Pfd.Read(Moved(Own("v2_unit_inner_left_flight1_038"), "4000", -996.46f, y, "5000", new A350Rgba(1, 0, 1, 1)));
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("Selected altitude: 4000, cyan", lines);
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
    // 2.0.0 climbing through 15250 ft in STD with FL160 selected: the symbol at y 128, clipped.
    [Theory]
    [InlineData(38f)]
    [InlineData(60f)]
    [InlineData(90f)]
    [InlineData(128.1f)]
    [InlineData(160f)]
    public void A_hidden_selected_flight_level_above_the_tape_is_no_fma_column(float y)
    {
        var cap = Own("v2_pfd_cpt_doh_climb_fl160");
        Assert.Contains(cap.Texts, t => t.Text == "160" && t.Clipped && Math.Abs(t.Y - 128.1f) < 1);
        var lines = A350Pfd.Read(Moved(cap, "160", 128.1f, y));
        Assert.Equal("Selected altitude: FL 160, cyan", Assert.Single(lines, l => l.Contains("160")));
        Assert.DoesNotContain(lines, l => l.StartsWith("FMA approach", StringComparison.Ordinal));
        Assert.Equal("FMA engagement: 1 FD 2; A/THR, white", lines.Single(l => l.StartsWith("FMA engagement", StringComparison.Ordinal)));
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

    // In STD the baro showed no text on 1.2.8, so the symbol passing it read as a baro of its own. 2.0.0 writes "STD" (cyan, x 626,
    // y 658): in the FL220 cruise with 3500 selected for the descent, the readout "FL" and "35" under the tape, its symbol clipped far below.
    [Theory]
    [InlineData(657f)]
    [InlineData(690f)]
    public void A_hidden_selected_flight_level_below_the_tape_is_no_baro(float y)
    {
        var lines = A350Pfd.Read(Moved(Own("v2_pfd_cpt_doh_cruise_std"), "35", 6864.9f, y));
        Assert.Equal("Selected altitude: FL 35, cyan", Assert.Single(lines, l => l.Contains("35, cyan")));
        Assert.Equal("Baro: STD, cyan", Assert.Single(lines, l => l.StartsWith("Baro", StringComparison.Ordinal)));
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
    // 2.0.0 writes it as a text with no box around it (the flight OMDB to OTHH: the cruise, then QNH 1020 in the descent).
    [Fact]
    public void Std_reads_as_the_baro()
    {
        Assert.Contains("Baro: STD, cyan", A350Pfd.Read(Own("v2_pfd_cpt_doh_cruise_std")));
        var qnh = A350Pfd.Read(Own("v2_unit_inner_left_flight1_170"));
        Assert.Contains("QNH: 1020, cyan", qnh);
        Assert.DoesNotContain(qnh, l => l.Contains("STD", StringComparison.Ordinal));
    }

    // Under the speed tape in the climb (live 2026-10-28, ".681" green at x 50, y 657 in STD at FL226): the Mach number,
    // which read bare.
    [Fact]
    public void The_mach_number_under_the_speed_tape_reads_by_name()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_doh_cruise_std"));
        Assert.Contains("Mach: 0.729, green", lines);
        Assert.DoesNotContain(".729, green", lines);
    }

    // The FMA's fourth column holds the approach capability (APPR1, LAND3 SINGLE) and, on its third row, the minimum the
    // pilot set on PERF APPR: "RADIO" white and its height cyan (the downwind at OMDB, RADIO 50). It read as part of the
    // capability ("FMA approach: APPR1, white; RADIO, white; 50, cyan").
    // 2.0.0 before the ILS 34L at OTHH: APPR1 and a BARO minimum of 229.
    [Fact]
    public void The_minimum_reads_apart_from_the_approach_capability()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_doh_downwind_ls"));
        Assert.Contains("FMA approach: APPR1, white", lines);
        Assert.Contains("Minimum: BARO 229, cyan", lines);
    }

    // Live 2026-10-28 the PFD said "Selected speed: 305, cyan" with the speed managed. The selected heading off the
    // scale is a cyan number at the scale's end, here its left end (x 192, y 690: stopped on OMDB 12L heading 121 with
    // 305 selected), inside the speed tape's band, so it was read twice: as a speed and as the heading.
    // On 2.0.0 the descent to OTHH has it (240 selected, 337 flown, 2026-12-25).
    [Fact]
    public void The_off_scale_selected_heading_is_not_a_speed()
    {
        var lines = A350Pfd.Read(Own("v2_unit_inner_left_flight3_des_030"));
        Assert.Contains("Selected heading: 240, cyan", lines);
        Assert.DoesNotContain("Selected speed: 240, cyan", lines);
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

    // The managed target, the selected one's triangle in magenta: 145 in the take-off (V2), 323 in the managed descent.
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_041", "Speed target: 145, magenta")]
    [InlineData("v2_unit_inner_left_flight1_121", "Speed target: 302, magenta")]
    [InlineData("v2_unit_inner_left_flight1_163", "Speed target: 323, magenta")]
    public void The_managed_speed_target_reads_its_whole_knot_off_the_tape(string fixture, string line) =>
        Assert.Equal(line, Assert.Single(A350Pfd.Read(Own(fixture)), l => l.StartsWith("Speed target", StringComparison.Ordinal)
            || l.StartsWith("Selected speed", StringComparison.Ordinal)));

    // V1 as the take-off roll reaches it: a dash across the tape with a "1" beside it, which once read as a selected speed of 1 knot.
    [Fact]
    public void V1_on_the_tape_reads_its_speed()
    {
        var lines = A350Pfd.Read(Own("v2_unit_inner_left_flight1_041"));
        Assert.Contains("V1: 139, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal));
    }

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

    // 2.0.0 at 184 kt before the ILS 34L at OTHH: S on the tape, F not.
    [Fact]
    public void S_reads_off_its_own_sprite()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_doh_downwind_ls"));
        Assert.Contains("S speed: 163, green", lines);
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
    // 2.0.0 on heading 250 to the ILS 34L at OTHH (111.90, course 336): the ident's row holds the frequency too.
    [Fact]
    public void The_ls_block_and_an_off_scale_course_read_as_themselves()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_doh_downwind_ls"));
        Assert.Contains("LS: ILS, 111.90, 18.1 NM, magenta", lines);
        Assert.Equal("LS course: 336, magenta", Assert.Single(lines, l => l.Contains("336")));
        // The magenta course is no speed target; the speed here is the pilot's, 190.
        Assert.DoesNotContain(lines, l => l.StartsWith("Speed target", StringComparison.Ordinal));
        Assert.Equal("Selected speed: 190, cyan", Assert.Single(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal)));
    }

    // Before its ident decodes the block shows the frequency and DME alone: still the LS block.
    [Fact]
    public void The_ls_block_reads_before_its_ident_is_drawn()
    {
        var cap = Own("v2_pfd_cpt_doh_downwind_ls");
        Assert.Single(cap.Texts, t => t.Text == "111.90");   // the ident's row, y 689
        var lines = A350Pfd.Read(cap with { Texts = cap.Texts.Where(t => t.Text != "111.90").ToList() });
        Assert.Contains("LS: ILS, 111.90, 18.1 NM, magenta", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("111."));
    }

    // Live on the arrival to OMDB (2026-10-30): far out the ident's row holds the frequency too, "LS: 110.10 110.10, 9.6 NM".
    [Fact]
    public void A_frequency_in_the_idents_row_reads_once()
    {
        var cap = Own("v2_pfd_cpt_doh_downwind_ls");
        Assert.Contains(cap.Texts, t => t.Text == "111.90" && t.Y == 689);
        Assert.Contains(cap.Texts, t => t.Text == "111." && t.Y == 717);
        Assert.Equal("LS: ILS, 111.90, 18.1 NM, magenta", Assert.Single(A350Pfd.Read(cap), l => l.Contains("111")));
    }

    // Review 2026-10-28 (minor 9): the block's rows were taken in order, the ident by being all letters, so an ident with
    // digits (an FLS or GLS one) shifted every row: "LS: R22, 110.10 NM". Each row has its own line: ident at y 689,
    // frequency at 717, DME at 745.
    [Fact]
    public void An_ident_with_digits_keeps_the_ls_blocks_rows_in_place()
    {
        var cap = Own("v2_pfd_cpt_doh_downwind_ls");
        var lines = A350Pfd.Read(cap with { Texts = cap.Texts.Select(t => t.Text == "111.90" ? t with { Text = "R22" } : t).ToList() });
        Assert.Contains("LS: ILS, R22 111.90, 18.1 NM, magenta", lines);
    }

    // Review 2026-10-29 (minors 4 and 5): a magenta text in the LS block's area but on none of its three lines, and a cyan
    // number in the PFD's lower right outside the held selected-altitude symbol's place, were taken and never read.
    [Fact]
    public void No_text_near_the_ls_block_or_the_altitude_tape_is_dropped_silently()
    {
        var cap = Own("v2_pfd_cpt_doh_downwind_ls");
        var texts = cap.Texts.ToList();
        texts.Add(new DrawnText("XYZ", 37, 703, 37, 703, 1, new A350Rgba(1, 0.467f, 0.914f, 1)));
        texts.Add(new DrawnText("25", 690, 760, 690, 760, 1, new A350Rgba(0, 1, 1, 1)));
        var lines = A350Pfd.Read(cap with { Texts = texts });
        Assert.Contains(lines, l => l.Contains("XYZ", StringComparison.Ordinal));
        Assert.Contains("25, cyan", lines);
        Assert.Contains("LS: ILS, 111.90, 18.1 NM, magenta", lines);
        Assert.Contains("Selected altitude: 3000, cyan", lines);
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

    // The track's green diamond (no track was noted down with the recordings: the wind's side of the heading is what they agree on), and parked,
    // where the track is the heading.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_turn_left", "Selected heading: 240, cyan", "Track: 283, green")]
    [InlineData("v2_pfd_cpt_flight_flaps_3", "Selected heading: 318, cyan", "Track: 322, green")]
    [InlineData("v2_pfd_cpt_flight_trk_fpa", "Selected track: 323, cyan", "Track: 320, green")]
    [InlineData("v2_pfd_cpt_flight2_lined_up_trim_set", "Heading: 048", "Track: 048, green")]
    public void The_heading_scale_reads_the_selected_heading_and_track(string fixture, string selected, string track)
    {
        var lines = A350Pfd.Read(Own(fixture));
        Assert.Contains(selected, lines);
        Assert.Contains(track, lines);
    }

    // 2.0.0 established on the localizer of 34L at OTHH, the flaps on their way to 2 (cyan). The track diamond: the test above.
    [Fact]
    public void In_loc_there_is_no_selected_heading_and_the_flaps_read_their_configuration()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_doh_loc_flaps_2"));
        Assert.Contains("FMA lateral: LOC, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected heading", StringComparison.Ordinal));
        Assert.Contains("Flaps: 2, cyan", lines);
        Assert.Contains("F speed: 147, green", lines);
        Assert.DoesNotContain(lines, l => l is "S, white" or "F, white" or "2, cyan");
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
    // 2.0.0 in the FL220 cruise: "6710M" above the tape, "6710" in the box under it.
    [Fact]
    public void Metric_altitude_boxes_are_read_by_name()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_metric_alt")).ToList();
        int selected = lines.IndexOf("Selected altitude: 220, cyan"), altitude = lines.IndexOf("Altitude: 21999 feet, green");
        Assert.True(selected >= 0 && altitude >= 0);
        Assert.Equal("Selected altitude in meters: 6710, cyan", lines[selected + 1]);
        Assert.Equal("Altitude in meters: 6710, green", lines[altitude + 1]);
        Assert.DoesNotContain(lines, l => l.Contains("6710M") || l == "6710, green");
    }

    // Plan 07 Task 5, on 1.2.8 (live 2026-11-02, descending through 4,900 ft to 2,500 on the approach): METRIC ALT on, the PFD said
    // "Selected altitude in metres: 760" and "Altitude in metres" (meters since plan v2-04 Task F5) beside the feet; pressed off, no metric line at all. The captures
    // are the standalone draw's (no speed tape: its sim asks answer with defaults), which the altitude side does not need.
    // On 2.0.0 (the approach to OTHH, 2026-12-25) both figures of the selected altitude are white on the glideslope.
    [Fact]
    public void The_two_metric_altitudes_read_apart_and_in_their_own_colours()
    {
        var read = A350Pfd.ReadParts(Own("v2_unit_inner_left_flight3_app_030"));
        Assert.Contains("Selected altitude: 3000, white", read.Lines);
        Assert.Contains("Selected altitude in meters: 910, white", read.Lines);
        Assert.Contains("Altitude in meters: 640, green", read.Lines);
        Assert.DoesNotContain(read.Rest, l => l.Contains("910"));
    }

    // Plan 07 Task 1, live 2026-11-02 on 1.2.8: the OIS's time compression
    // at 2X in the FL200 cruise and its pause at the top of descent each read as the PFD draws them, in red.
    [Theory]
    [InlineData("v2_pfd_cpt_cruise_sim_rate", "SIM RATE: 2X, red", Skip = "needs a 2.0.0 capture: flying at sim rate 2X (the PFD's red SIM RATE line)")]
    [InlineData("v2_pfd_cpt_doh_paused", "SIM PAUSED, red")]
    public void The_sim_rate_and_pause_lines_read_as_drawn(string fixture, string line) =>
        Assert.Contains(line, A350Pfd.Read(Own(fixture)));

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
    [Fact(Skip = "needs a 2.0.0 capture: a constraint (magenta) ahead beyond the altitude tape; 2.0.0 draws a symbol out of range off the screen (y -643 here), where none is read")]
    public void A_held_constraint_beyond_the_clip_still_reads()
    {
        var cap = Own("v2_unit_inner_right_flight1_187");
        Assert.Single(cap.Texts, t => t.Clipped && t.Text == "3000");
        var magenta = new A350Rgba(1, 0, 1, 1);
        var lines = A350Pfd.Read(cap with { Texts = cap.Texts.Select(t => t.Clipped && t.Text == "3000" ? t with { Text = "5000", Colour = magenta } : t).ToList() });
        Assert.Contains("Altitude constraint: 5000, magenta", lines);
        Assert.Contains("FMA approach: LAND3; DUAL, white", lines);
    }

    // Landed at OMDB after an autoland (live 2026-10-30): the PFD clips its altitude tape, and
    // the tape's labels ("010" at y 50) and the selected altitude held at the screen's top ("3000", white, y 38) are drawn
    // beyond the clip, in the FMA strip over its fourth column. On final the column was re-read four times in 15 s as the
    // labels scrolled ("LAND3; DUAL; 3000", "LAND3 3000; DUAL"...). A text drawn outside the clip is not on the screen.
    // 2.0.0 in the flare at OTHH: the symbol at y -643, white, and the speed tape's "080" at its foot, both clipped.
    [Fact]
    public void Texts_drawn_outside_the_clip_are_not_read()
    {
        var cap = Own("v2_unit_inner_right_flight1_187");
        Assert.Contains(cap.Texts, t => t.Clipped && t.Text == "3000");
        Assert.Contains(cap.Texts, t => t.Clipped && t.Text == "080");
        var lines = A350Pfd.Read(cap);
        Assert.Contains("FMA approach: LAND3; DUAL, white", lines);
        // The selected altitude's readout above the tape (x 688, y 172) is on the screen: white here, with LAND.
        Assert.Equal("Selected altitude: 3000, white", Assert.Single(lines, l => l.Contains("3000")));
        Assert.DoesNotContain(lines, l => l.Contains("080"));
    }

    // The automatic emergency descent (1.2.8, 2026-11-03, the OIS's DEPRESSURISATION at FL310): the PFD's red message on two lines at the
    // attitude's centre (x 359), "AUTO EMER DES" over "ENGAGED" 30 px under it (over "IN 12 S" while it counted down). They were said
    // apart, the second line on the old flags row whatever the message's own row said.
    // On 2.0.0 between Dubai and Doha, 2026-12-25.
    [Theory]
    [InlineData("001", "AUTO EMER DES IN 0 S, red")]
    [InlineData("010", "AUTO EMER DES ENGAGED, red")]
    public void A_two_line_message_at_the_pfds_centre_reads_as_one(string recording, string message)
    {
        var read = A350Pfd.ReadParts(Own("v2_unit_inner_left_flight3_autoemer_" + recording));
        Assert.Contains(message, read.Rest);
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

    // 2.0.0 on the stand at OMDB, the lever at half, says how far.
    [Fact]
    public void The_speed_brake_reads_from_its_sprite()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_spoilers_half")).ToList();
        Assert.Contains("Speed brake: half, green", lines);
        Assert.Equal("Parking brake: on", lines[lines.IndexOf("Speed brake: half, green") + 1]);   // the lower PFD, no flaps out
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_ground")), l => l.StartsWith("Speed brake", StringComparison.Ordinal));
    }

    // Live 2026-11-16 (OMDB to OTHH): the PFD read "Speed brake: extended" on the runway with the ground spoilers only armed. The
    // spoiler symbol (atlas 653,80) is drawn for both; a green bar under it tells them apart: armed, a fixed bar below the symbol
    // (y 920 to 928.5); extended, a bar whose top rises into it with the deflection (quarter 908, half 905, full 902, on the stand;
    // half 897 with the engines running). Neither armed nor out, neither is drawn.
    [Theory]
    [InlineData("v2_nd_navaid_min", "Ground spoilers: armed, cyan")]
    [InlineData("v2_pfd_cpt_flight2_ready_for_takeoff", "Ground spoilers: armed, cyan")]
    [InlineData("v2_pfd_spoilers_half", "Speed brake: half, green")]
    [InlineData("v2_pfd_spoilers_full", "Speed brake: full, green")]
    [InlineData("v2_unit_inner_left_flight1_202", "Ground spoilers: extended, green")]
    public void Armed_ground_spoilers_read_apart_from_an_extended_speed_brake(string fixture, string expected)
    {
        Assert.Equal(expected, Assert.Single(A350Pfd.Read(Own(fixture)),
            l => l.StartsWith("Speed brake", StringComparison.Ordinal) || l.StartsWith("Ground spoilers", StringComparison.Ordinal)));
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_ground")),
            l => l.StartsWith("Speed brake", StringComparison.Ordinal) || l.StartsWith("Ground spoilers", StringComparison.Ordinal));
    }

    // The speed tape's strips, each read at its end: VMAX's red barber pole at its foot (340 kt clean, 187 with flaps 2, 250 with the gear
    // out), VLS's thin amber strip, V alpha prot's amber and black pole and V alpha max's red strip at their tops. One beyond the tape is
    // off the scale and not read.
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_085", "VLS: 158, amber", "V alpha prot: 152, amber", "V alpha max: 141, red")]
    [InlineData("v2_unit_inner_left_flight1_055", "VLS: 125, amber", "V alpha prot: 103, amber", "V alpha max: 95, red")]
    [InlineData("v2_unit_inner_left_flight1_121", "VMAX: 340, red")]
    [InlineData("v2_pfd_cpt_flight_level_10000", "VMAX: 250, red")]
    [InlineData("v2_pfd_cpt_flight_flaps_full", "VMAX: 186, red", "V alpha prot: 114, amber")]
    [InlineData("v2_pfd_cpt_ground")]
    public void The_speed_tape_says_its_caution_strips_where_it_shows_them(string fixture, params string[] said) =>
        Assert.Equal(said, A350Pfd.Read(Own(fixture)).Where(l => l.StartsWith("VLS:", StringComparison.Ordinal)
            || l.StartsWith("VMAX:", StringComparison.Ordinal) || l.StartsWith("V alpha", StringComparison.Ordinal)));

    // The managed descent's margins round its target, the overspeed protection's "=" above VMAX, and the mark at the flaps' limit with 1+F.
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_163", "Speed margins: 303 to 335, magenta")]
    [InlineData("v2_unit_inner_left_flight1_163", "Overspeed protection: 350, green")]
    [InlineData("v2_pfd_cpt_flight_flaps_1", "Speed mark: 210 to 220, green")]
    public void The_speed_tape_says_its_margins_and_marks(string fixture, string line) => Assert.Contains(line, A350Pfd.Read(Own(fixture)));

    // Plan 24, the flight of 2026-11-03: the PFD's symbols that are sprites, each named from where and when it was drawn and the
    // manual's lower PFD ("slat/flap, gear and speed brake configuration, parking brake, pitch trim"): on the stand the LS course pin
    // on the heading scale (7 px a degree from the index; OMDB, 2026-12-25, the course typed as 040), the gear's hatched triangle.
    [Fact]
    public void On_the_stand_it_reads_the_ls_course_and_the_gear()
    {
        var lines = A350Pfd.Read(Own("v2_pfd_cpt_stand_ls_course"));   // engines off: no sidestick order is drawn, and no trim band
        Assert.Contains("LS course: 040, magenta", lines);
        Assert.Contains("LS: ILS, 110.90, 1.7 NM, magenta", lines);
        Assert.Contains("Landing gear: down and locked, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Sidestick order", StringComparison.Ordinal) || l.StartsWith("Pitch trim", StringComparison.Ordinal));
    }

    // Lined up with the trim set, the pointer green in its band; at the stop after the landing amber out of it, the yaw bar beside its center.
    // Before the FMS gives a trim the pointer is white, and nothing is said of it.
    [Fact]
    public void The_ground_symbols_read()
    {
        var linedUp = A350Pfd.Read(Own("v2_pfd_cpt_flight2_lined_up_trim_set"));
        Assert.Contains("Sidestick order: centered, white", linedUp);
        Assert.Contains("Landing gear: down and locked, green", linedUp);
        Assert.Contains("Pitch trim: in the take-off range, green", linedUp);
        var landed = A350Pfd.Read(Own("v2_unit_inner_left_flight1_202"));
        Assert.Contains("Yaw bar: right of center, green", landed);
        Assert.Contains("Pitch trim: out of the take-off range, amber", landed);
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_ground")), l => l.StartsWith("Pitch trim", StringComparison.Ordinal));
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_unit_inner_left_flight1_121")), l => l.StartsWith("Landing gear", StringComparison.Ordinal));
    }

    // The rotation: the sidestick's order, the yaw bar and the tail strike pitch limit.
    [Fact]
    public void The_rotation_reads_its_symbols()
    {
        var lines = A350Pfd.Read(Own("v2_unit_inner_left_flight1_041"));
        Assert.Contains("Sidestick order: up, white", lines);
        Assert.Contains("Yaw bar: left of center, green", lines);
        Assert.Contains("Tail strike pitch limit, amber", lines);
    }

    // The speed trend, a yellow line from the tape's index to the speed in ten seconds, 47 kt long at most; none under the tape's 30 kt.
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_085", "Speed trend: increasing to 176 knots, yellow")]
    [InlineData("v2_unit_inner_left_flight1_041", "Speed trend: increasing to 200 knots or more, yellow")]
    [InlineData("v2_unit_inner_left_flight1_121", "Speed trend: decreasing to 325 knots, yellow")]
    [InlineData("v2_unit_inner_left_flight1_202", "Speed trend: decreasing to less than 30 knots, yellow")]
    public void It_reads_the_speed_trend_to_its_tip(string fixture, string trend) => Assert.Contains(trend, A350Pfd.Read(Own(fixture)));

    // While a speed is selected, the speed the FMS would fly: a magenta dot, half of it at the tape's end while beyond it.
    [Theory]
    [InlineData("v2_pfd_cpt_doh_loc_flaps_2", "Short-term managed speed: 147, magenta")]
    [InlineData("v2_pfd_cpt_flight_flaps_full", "Short-term managed speed: above the scale, magenta")]
    public void It_reads_the_short_term_managed_speed(string fixture, string line) => Assert.Contains(line, A350Pfd.Read(Own(fixture)));

    // With the LS block shown the course's value is drawn beside the pin as well (read as "LS course: 040"): said once.
    [Theory]
    [InlineData("v2_pfd_cpt_doh_loc_flaps_2")]   // the pin on the scale
    [InlineData("v2_pfd_cpt_doh_downwind_ls")]   // off it, its number
    public void The_ls_course_is_said_once_when_its_value_is_drawn(string fixture) =>
        Assert.Equal("LS course: 336, magenta", Assert.Single(A350Pfd.Read(Own(fixture)), l => l.StartsWith("LS course:", StringComparison.Ordinal)));

    // The flight director's two green bars across the attitude, a bar off its center the command (8.8 px a degree of pitch, the ladder's).
    [Theory]
    [InlineData("v2_unit_inner_left_flight1_085", "Flight director: pitch 5.7 degrees down, roll left, green")]
    [InlineData("v2_unit_inner_left_flight1_041", "Flight director: pitch 8.2 degrees up, green")]   // the take-off: no roll bar, the yaw bar instead
    [InlineData("v2_unit_inner_left_flight1_163", "Flight director: centered, green")]
    public void It_reads_the_flight_directors_command(string fixture, string fd) => Assert.Contains(fd, A350Pfd.Read(Own(fixture)));

    // The slip index, the trapezoid under the roll pointer, both turned with the bank: found however turned, its offset across the pointer.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_level_10000")]
    [InlineData("v2_unit_inner_left_flight1_073")]   // 37 degrees of bank
    public void It_reads_the_slip_index_level_and_in_a_turn(string fixture) => Assert.Contains("Slip index: centered, yellow", A350Pfd.Read(Own(fixture)));

    [Fact]
    public void A_slip_to_one_side_is_said()
    {
        var own = Own("v2_pfd_cpt_flight_level_10000");
        IReadOnlyList<string> Moved(float by) => A350Pfd.Read(own with
        {
            Shapes = own.Shapes!.Select(s => Math.Abs(s.X1 - s.X0 - 52.4f) < 1 && Math.Abs(s.Y0 - 207) < 1.5f ? s with { X0 = s.X0 + by, X1 = s.X1 + by } : s).ToList(),
        });
        Assert.Contains("Slip index: right of center, yellow", Moved(8));
        Assert.Contains("Slip index: left of center, yellow", Moved(-8));
    }

    // The linear deviation: the computed vertical profile's place off the altitude tape, in hundreds of feet. The side comes from the half dot
    // at the tape's end, or, with the draw's shapes gone, from the end the figure stands at.
    [Fact]
    public void It_reads_the_linear_deviation_and_its_side_without_the_dot()
    {
        var pfd = Own("v2_unit_inner_left_flight3_autoemer_010");
        var said = Assert.Single(A350Pfd.Read(pfd), l => l.StartsWith("Linear deviation: ", StringComparison.Ordinal));
        Assert.EndsWith("00 feet below the profile, green", said);
        Assert.Contains(said, A350Pfd.Read(pfd with { Shapes = Array.Empty<DrawnShape>() }));
    }
}
