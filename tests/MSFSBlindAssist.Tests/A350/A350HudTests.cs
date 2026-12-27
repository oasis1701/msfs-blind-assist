using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The HUD on 2.0.0 (plan v2-04): fitted (L:INI_IS_HUD 1), the captain's combiner deployed (L:INI_HUD_LEFT_STATE 1) on the stand at EDHI,
// live 2026-12-19, both engines at idle, the parking brake set. The sim beside the captures: 0.5 kt indicated, 28 ft indicated on QNH 995,
// magnetic heading 011.1, pitch 0.24 up, bank 0.0, ground speed 0; the FCU at speed 100, heading dashes, altitude 100. All green, its FMA
// in the PFD's columns, its scales' numbers cut off at their ends by the clip. What only flight draws is read from the recordings of the
// flight to OTHH, 2026-12-24.
public class A350HudTests
{
    private const string Flight = "needs a 2.0.0 capture: the HUD deployed in flight";

    private static IReadOnlyList<string> Read(string fixture) => A350GroundDisplays.ReadHud(A350Fixtures.Capture(fixture + ".json"));

    private static readonly string[] Stand =
    {
        "FMA vertical: ALT, green", "FMA lateral: HDG, green", "FMA engagement: 1 FD 2, green", "Ground speed: 0, green",
        "Speed: 30 knots or less, green", "Speed target: 100, green", "Altitude: 28 feet, green",
        "Flight path vector: on the heading, green", "Energy chevrons: level with the flight path vector, green", "Selected altitude: 100, green",
        "QNH: 995, green", "Speed scale: 40, 60, green", "Altitude scale: 005, 000, 005, green",
        "Pitch: 0.2 degrees down", "Heading: 011, green", "Bank: wings level", "Heading scale: 00, 01, 02, green", "Pitch scale: -5, -10, green",
    };

    // Every line the deployed HUD reads on the stand, against the sim: the speed tape on its 30 kt floor (0.5 kt), the speed target on
    // its filled box (the FCU's 100), the altitude off the tape and drum (28 ft), the selected altitude on the tape at its height (the
    // FCU's 100), the heading off the horizon's labels at the boresight (011.1), wings level (0.0), QNH 995, ground speed 0. The flight
    // path vector (the 1.2.8 sprite, HudElements.png 14,166, found again) is drawn at x 800, the boresight, on the horizon: wings level
    // that is "on the heading" (its drift in flight: The_flight_path_vector_says_its_drift). Both sides draw the same.
    [Theory]
    [InlineData("v2_hud_cpt_deployed_stand")]
    [InlineData("v2_hud_fo_deployed_stand")]
    public void On_the_stand_it_reads_its_scales_and_values_as_the_sim_has_them(string fixture) =>
        Assert.Equal(Stand, Read(fixture));

    // Decluttered it draws no ladder, so no pitch.
    [Fact]
    public void Without_its_ladder_it_says_no_pitch() =>
        Assert.DoesNotContain(Read("v2_hud_cpt_deployed_stand_declutter"), l => l.StartsWith("Pitch:", StringComparison.Ordinal));

    // DECLUTTER on (the captain's): the tapes, the selected altitude, the pitch ladder and the FMA's ALT and HDG go; the heading scale,
    // QNH, ground speed and the flight directors stay.
    [Fact]
    public void Decluttered_it_reads_less()
    {
        Assert.Equal(new[]
        {
            "FMA engagement: 1 FD 2, green", "Ground speed: 0, green", "Flight path vector: on the heading, green",
            "Energy chevrons: level with the flight path vector, green", "QNH: 995, green",
            "Heading: 011, green", "Bank: wings level", "Heading scale: 00, 01, 02, green",
        }, Read("v2_hud_cpt_deployed_stand_declutter"));
    }

    // X-WIND mode draws the same texts as normal on the stand: it reads the same.
    [Fact]
    public void In_crosswind_mode_on_the_stand_it_reads_as_normal() =>
        Assert.Equal(Stand, Read("v2_hud_cpt_deployed_stand_xwind"));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Its_numbers_read_the_same_in_every_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(Stand, Read("v2_hud_cpt_deployed_stand"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // Review 3 (I4): what it does not name reads as drawn, as every other display's does: a flag or a word it does not know was lost.
    [Fact]
    public void What_it_does_not_name_reads_as_drawn()
    {
        var capture = A350Fixtures.Capture("v2_hud_cpt_deployed_stand.json");
        var flag = capture.Texts.First(t => t.Text.Trim() == "HDG") with { Text = "BIRD OFF", X = 700, Y = 600 };
        Assert.Contains("BIRD OFF, green", A350GroundDisplays.ReadHud(capture with { Texts = capture.Texts.Append(flag).ToList() }));
    }

    // The reader's own word for a draw with no text; its display panel reads such a draw dark (A350StandbyDisplayTests.A_stowed_hud_reads_dark).
    [Fact]
    public void Stowed_it_is_blank()
    {
        Assert.Equal(new[] { "HUD: blank" }, Read("v2_hud_cpt_stowed"));
        Assert.Equal(new[] { "HUD: blank" }, A350GroundDisplays.ReadHud(new A350DrawCapture("HUD", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 0)));
    }

    // In flight on 2.0.0 (OMDB to OTHH, 2026-12-24): the pitch ladder's labels, turned with the bank or cut off on one side, are its scale,
    // never lines of their own ("-5, green" twice, "-10 -10, green"), and never part of another line.
    [Theory]
    [InlineData("v2_hud_cpt_flight_approach", "Pitch scale: -5, -10, -15, green", "Heading scale: 15, 16, green")]
    [InlineData("v2_hud_cpt_flight_cruise", "Pitch scale: -5, -10, green", "Heading scale: 27, 28, 29, green")]
    [InlineData("v2_hud_cpt_flight_turn", "Pitch scale: -5, -10, green", "Heading scale: 26, 27, 28, 29, green")]
    [InlineData("v2_hud_cpt_flight_one_heading", "Pitch scale: -5, -10, -15, green", "Heading scale: 29, green")]
    public void In_flight_its_scale_figures_are_its_scales(string fixture, string pitch, string heading)
    {
        var lines = Read(fixture);
        Assert.Contains(pitch, lines);
        Assert.Contains(heading, lines);
        Assert.DoesNotContain(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^-\d"));
    }

    // In a turn the horizon's figures rise among the FMA's columns, and the minimum's value stands under the engagement column, its BARO under
    // the lateral one: "FMA engagement: 29; ap1; 1 FD 2 300; 229 A/THR" before. The PFD recorded in the same turn: selected heading 300,
    // minimum BARO 229.
    [Fact]
    public void In_a_turn_neither_the_horizons_figures_nor_the_minimum_are_read_as_a_mode()
    {
        var lines = Read("v2_hud_cpt_flight_turn");
        Assert.Contains("FMA engagement: AP1; 1 FD 2; A/THR, green", lines);
        Assert.Contains("FMA lateral: HDG, green", lines);
        Assert.Contains("FMA approach: APPR1, green", lines);   // the PFD's own column; "HDG APPR1" before
        Assert.Contains("Minimum: BARO 229, green", lines);
        Assert.Contains("Selected heading: 300, green", lines);
        Assert.Contains("Selected altitude: 3000, green", lines);
        Assert.Contains("Bank: 25 degrees right", lines);
    }

    // METRIC ALT, the cruise at FL220: the metres have lines of their own, named as the PFD names them (v2_pfd_metric_alt); they stood in the
    // selected altitude ("220 6710") and as drawn ("6710M", "M") before.
    [Fact]
    public void The_metric_altitudes_have_lines_of_their_own()
    {
        var lines = Read("v2_hud_cpt_flight_cruise");
        Assert.Contains("Selected altitude: 220, green", lines);
        Assert.Contains("Selected altitude in meters: 6710, green", lines);
        Assert.Contains("Altitude in meters: 6710, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("6710", StringComparison.Ordinal) || l.StartsWith("M,", StringComparison.Ordinal));
    }

    // The target beside the horizon is the selected track while the FMA shows TRACK, as on the PFD.
    [Fact]
    public void With_the_track_mode_the_target_is_the_selected_track()
    {
        var capture = A350Fixtures.Capture("v2_hud_cpt_flight_turn.json");
        var track = capture with { Texts = capture.Texts.Select(t => t.Text.Trim() == "HDG" ? t with { Text = "TRACK" } : t).ToList() };
        Assert.Contains("Selected track: 300, green", A350GroundDisplays.ReadHud(track));
    }

    // One heading label left on the glass: the ladder proves its row, so the heading and, off the ladder, the bank still read. It stood in the
    // speed scale before ("Speed scale: 29, 160, 180, 200, 220").
    [Fact]
    public void One_heading_label_alone_still_gives_the_heading()
    {
        var lines = Read("v2_hud_cpt_flight_one_heading");
        Assert.Contains("Heading: 300, green", lines);
        Assert.Contains("Bank: wings level", lines);
        Assert.Contains("Speed scale: 160, 180, 200, 220, green", lines);
    }

    // What no scale explains is still read as drawn: the N of every flight frame. The figure by the triangle at the altitude tape is the
    // linear deviation.
    [Fact]
    public void In_flight_what_it_does_not_know_still_reads_as_drawn()
    {
        var lines = Read("v2_hud_cpt_flight_approach");
        Assert.Contains("N, green", lines);
        Assert.DoesNotContain("13, green", lines);
        Assert.Contains("Linear deviation: 1300 feet above the profile, green", lines);
    }

    // The satellite approach RNAV 34R at OTHH, 2026-12-27: double diamonds on the ILS's scales, in the same seconds as the PFD's
    // (A350PfdDeviationTests). The PFD draws its glideslope scale closer together toward its ends, the HUD does not: 1.3 dots there, 1.1 here.
    [Theory]
    [InlineData("intercept", "More than 2 dots left of localizer", "1.1 dots below glideslope")]
    [InlineData("turning_on", "1.4 dots left of localizer", "More than 2 dots below glideslope")]
    [InlineData("go_around", "More than 2 dots right of localizer", "More than 2 dots above glideslope")]
    public void A_satellite_approachs_marks_read_as_the_ils_ones_do(string moment, string localizer, string glideslope)
    {
        var lines = Read("v2_hud_cpt_fls_" + moment);
        Assert.Equal(localizer + ", green", Assert.Single(lines, l => l.Contains("localizer", StringComparison.Ordinal)));
        Assert.Equal(glideslope + ", green", Assert.Single(lines, l => l.Contains("glideslope", StringComparison.Ordinal)));
        Assert.Single(lines, l => l.StartsWith("LS: FLS, OTHH34R, 3.0 degrees, ", StringComparison.Ordinal));
    }

    // Recorded with A350Capture on the way to OTHH, 2026-12-24: 033 in the cruise at FL220 with the metric altitudes on, 059 and 084 in the
    // descent, 095 managed towards the approach, 109 turning at 3000 feet, 159 to 183 on the ILS 34L intercept.
    [Theory]
    [InlineData("033", "MACH", "ALT CRZ", "NAV")]
    [InlineData("059", "THR DES; BTV", "DES; ALT", "NAV")]
    [InlineData("084", "THR IDLE; BTV", "DES; ALT", "NAV")]
    [InlineData("109", "SPEED; BTV", "ALT*", "HDG", "APPR1")]
    [InlineData("159", "SPEED; BTV", "ALT; G/S", "HDG; LOC", "LAND3; SINGLE")]
    [InlineData("183", "SPEED; BTV", "ALT; G/S", "LOC*", "LAND3; SINGLE")]
    public void The_fma_reads_by_column_in_flight(string recording, string autothrust, string vertical, string lateral, string? approach = null)
    {
        var lines = Read("v2_hud_cpt_flight1_" + recording);
        Assert.Contains($"FMA autothrust: {autothrust}, green", lines);
        Assert.Contains($"FMA vertical: {vertical}, green", lines);
        Assert.Contains($"FMA lateral: {lateral}, green", lines);
        Assert.Equal(approach == null ? null : $"FMA approach: {approach}, green", lines.FirstOrDefault(l => l.StartsWith("FMA approach: ", StringComparison.Ordinal)));
        Assert.Contains("FMA engagement: AP1; 1 FD 2; A/THR, green", lines);
    }

    // The selected heading is drawn at the glass's edge and turns with the horizon: at 109 it stood in the selected altitude ("3000 250"), at
    // 159 among the FMA's modes. The PFD recorded in the same seconds: selected heading 250 and 300, altitude 3000, minimum BARO 229.
    [Theory]
    [InlineData("109", "250")]
    [InlineData("159", "300")]
    public void In_a_turn_the_selected_heading_the_selected_altitude_and_the_minimum_stand_apart(string recording, string heading)
    {
        var lines = Read("v2_hud_cpt_flight1_" + recording);
        Assert.Contains($"Selected heading: {heading}, green", lines);
        Assert.Contains("Selected altitude: 3000, green", lines);
        Assert.Contains("Minimum: BARO 229, green", lines);
    }

    // Against the PFD recorded in the same cruise (v2_pfd_metric_alt): 324 knots, Mach 0.728, 21999 feet, heading 283, wind 303/46.
    [Fact]
    public void In_the_cruise_it_reads_speed_mach_altitude_heading_and_wind_as_the_pfd_does()
    {
        var lines = Read("v2_hud_cpt_flight1_033");
        Assert.Contains("Speed: 325 knots, green", lines);
        Assert.Contains("Mach: 0.729, green", lines);
        Assert.Contains("Altitude: 22000 feet, green", lines);
        Assert.Contains("Heading: 283, green", lines);
        Assert.Contains("Wind: 304 / 47, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Vertical speed: ", StringComparison.Ordinal));   // level: none drawn
    }

    [Theory]
    [InlineData("059", "1400")]
    [InlineData("084", "1700")]
    [InlineData("095", "2700")]
    [InlineData("109", "900")]
    public void Descending_it_reads_the_vertical_speed(string recording, string feet) =>
        Assert.Contains($"Vertical speed: {feet} feet per minute down, green", Read("v2_hud_cpt_flight1_" + recording));

    [Theory]
    [InlineData("109", "Heading: 174, green", "Bank: 25 degrees right")]
    [InlineData("159", "Heading: 283, green", "Bank: 21 degrees right")]
    [InlineData("183", "Heading: 319, green", "Bank: 16 degrees right")]
    public void In_a_turn_it_reads_heading_and_bank_off_the_turned_horizon(string recording, string heading, string bank)
    {
        var lines = Read("v2_hud_cpt_flight1_" + recording);
        Assert.Contains(heading, lines);
        Assert.Contains(bank, lines);
    }

    // The PFD of the same moment (6406 ft, 259 kt, heading 155) has 2.4 down. The ladder gives it: 64 px a degree, the -5 label's own y
    // 743.7 at the PFD's zero (eight moments of the flight to OTHH agree within 0.1).
    [Theory]
    [InlineData("v2_hud_cpt_flight1_095", "Pitch: 2.4 degrees down")]
    [InlineData("v2_hud_cpt_flight1_109", "Pitch: 3.3 degrees up")]   // in a 25 degree turn: the ladder unturned
    [InlineData("v2_hud_cpt_flight_cruise", "Pitch: 1.1 degrees up")]
    public void It_reads_its_pitch_in_flight(string fixture, string pitch) => Assert.Contains(pitch, Read(fixture));

    // The take-off at OTHH 34R of 2026-12-26 at about 68 knots, V1 139 and V2 145 in the FMS.
    [Fact]
    public void It_reads_v1_on_the_takeoff_run()
    {
        var lines = Read("v2_hud_cpt_takeoff_v1");
        Assert.Contains("V1: 139, green", lines);
        Assert.DoesNotContain(lines, l => l is "139, green" or "145, black");
    }

    // 321 knots with the target parked at 250, the VFE next, and the cue centered or off to a side.
    [Fact]
    public void It_reads_its_speed_tape_symbols_and_the_guidance_cue()
    {
        Assert.Contains("Speed target: 250, green", Read("v2_hud_cpt_flight1_084"));
        Assert.Contains("Guidance cue: up of the flight path vector, green", Read("v2_hud_cpt_flight1_084"));
        var approach = Read("v2_hud_cpt_flight1_095");
        Assert.Contains("VFE next: 256, green", approach);
        Assert.Contains("Guidance cue: centered on the flight path vector, green", approach);
        Assert.Contains("Guidance cue: up and right of the flight path vector, green", Read("v2_hud_cpt_flight1_176"));
    }

    // The arrival and the final to OMDB 30L of 2026-12-27, against the PFD recorded in the same seconds. The PFD's figures are these but for
    // a knot here and there: at 05 F speed 154, at 12 short-term managed speed 155, V alpha prot 122 and the trend to 148.
    [Theory]
    [InlineData("arr1", "Speed target: 230", "Speed margins: 210 to 235", "Green dot: 195", "Speed trend: decreasing to 222 knots",
        "Energy chevrons: level with the flight path vector", "Slip index: centered")]
    [InlineData("fin30l_05", "VMAX: 219", "VLS: 146", "F speed: 155", "VFE next: 206", "Speed target: 136",
        "Energy chevrons: level with the flight path vector", "0.8 dots right of localizer", "More than 2 dots below glideslope")]
    [InlineData("fin30l_12", "Speed target: 136", "Short-term managed speed: 154", "F speed: 154", "VLS: 146", "V alpha prot: 123", "V alpha max: 112",
        "Speed trend: decreasing to 147 knots", "Energy chevrons: above the flight path vector", "0.1 dots right of localizer", "2.0 dots below glideslope")]
    public void Its_marks_say_what_the_pfd_says(string recording, params string[] marks)
    {
        var lines = Read("v2_hud_cpt_flight5_" + recording);
        foreach (string mark in marks) Assert.Contains(mark + ", green", lines);
    }

    // Beyond its scale a mark is half drawn: the picture holds the lower and the left half, and the other two are those turned round.
    [Fact]
    public void A_mark_beyond_its_scale_says_its_side()
    {
        var above = Read("v2_hud_cpt_flight1_095");
        Assert.Contains("More than 2 dots above glideslope, green", above);
        Assert.Contains("More than 2 dots right of localizer, green", above);
        Assert.Contains("More than 2 dots below glideslope, green", Read("v2_hud_cpt_flight5_fin30l_05"));
    }

    // The right half was in none of 700 recordings: here the left one turned round and put at the scale's right end (its middle at x 800).
    [Fact]
    public void A_localizer_mark_at_the_scales_right_end_is_left_of_the_localizer()
    {
        var capture = A350Fixtures.Capture("v2_hud_cpt_flight1_095.json");
        var turned = capture.Shapes!.Select(s => !A350GroundDisplays.IsHudSprite(s, 1703, 70) ? s
            : s with { X0 = 1600 - s.X1, X1 = 1600 - s.X0, PatternA = -1, PatternD = -1, PatternX = 1600 - s.X1 + 1703 + 18, PatternY = s.Y0 + 70 + 25 }).ToArray();
        Assert.Contains("More than 2 dots left of localizer, green", A350GroundDisplays.ReadHud(capture with { Shapes = turned }));
    }

    // A mark parked at the tape's end is not on it, and the linear deviation's dot on the altitude tape is no speed.
    [Fact]
    public void A_mark_off_the_tape_is_not_read()
    {
        var turn = Read("v2_hud_cpt_flight_turn");
        Assert.DoesNotContain(turn, l => l.StartsWith("VLS: ", StringComparison.Ordinal) || l.StartsWith("V alpha max: ", StringComparison.Ordinal));
        Assert.Single(turn, l => l.StartsWith("Short-term managed speed: ", StringComparison.Ordinal));
        Assert.DoesNotContain(Read("v2_hud_cpt_flight5_arr1"), l => l.StartsWith("Short-term managed speed: ", StringComparison.Ordinal) || l.StartsWith("VLS: ", StringComparison.Ordinal));
    }

    // While a speed is selected the target's triangle is hollow.
    [Fact]
    public void With_a_speed_selected_it_says_the_selected_speed()
    {
        var turn = Read("v2_hud_cpt_flight_turn");
        Assert.Contains("Selected speed: 190, green", turn);
        Assert.Contains("S speed: 163, green", turn);
        Assert.DoesNotContain(turn, l => l.StartsWith("Speed target: ", StringComparison.Ordinal));
        Assert.Contains("More than 2 dots right of localizer, green", turn);
    }

    // The bar beside the vector: down when slower than the target, up when faster, 102 px (19 knots) at most.
    [Fact]
    public void The_speed_error_bar_says_how_far_off_the_target_the_speed_is()
    {
        Assert.Contains("Speed error bar: 4 knots below the target, green", Read("v2_hud_cpt_flight5_arr1"));    // 226 of 230
        Assert.Contains("Speed error bar: 14 knots above the target, green", Read("v2_hud_cpt_flight5_fin30l_12"));   // 150 of 136
        Assert.Contains("Speed error bar: 19 knots or more above the target, green", Read("v2_hud_cpt_flight_approach"));   // 259 of 132
        Assert.Contains("Speed error bar: on the target, green", Read("v2_hud_cpt_flight_cruise"));
    }

    // On the roll-out at 77 knots, the target 132 written in its black on green box: the scale's own 120, at the height such a box stands at, was
    // said as a second target and left out of the scale.
    [Fact]
    public void A_figure_of_the_speed_scale_is_no_target()
    {
        var rollOut = Read("v2_hud_cpt_flight3_app_143");
        Assert.Contains("Speed target: 132, green", rollOut);
        Assert.DoesNotContain("Speed target: 120, green", rollOut);
        Assert.Contains("Speed scale: 40, 60, 80, 100, 120, green", rollOut);
    }

    // The linear deviation's whole dot stands on the altitude tape at the profile's altitude, with no figure, on both displays.
    [Theory]
    [InlineData("v2_hud_cpt_flight5_arr1", "on the profile")]
    [InlineData("v2_hud_cpt_flight_turn", "270 feet below the profile")]
    public void The_linear_deviations_dot_says_how_far_off_the_profile_it_is(string recording, string deviation) =>
        Assert.Contains($"Linear deviation: {deviation}, green", Read(recording));

    [Theory]
    [InlineData("v2_pfd_cpt_descent_circled_1", "on the profile")]
    [InlineData("v2_pfd_cpt_doh_downwind_ls", "480 feet below the profile")]
    [InlineData("v2_unit_inner_left_flight1_187", "520 feet below the profile")]
    public void The_pfds_dot_says_the_same(string recording, string deviation) =>
        Assert.Equal($"Linear deviation: {deviation}, green", Assert.Single(A350Pfd.Read(A350Fixtures.OwnOf(recording + ".json", "PFD")!), l => l.StartsWith("Linear deviation: ", StringComparison.Ordinal)));

    // In the climb the trend's arrow ends where the tape shows no more.
    [Fact]
    public void A_trend_at_its_arrows_end_says_or_more() =>
        Assert.Contains("Speed trend: increasing to 96 knots or more, green", Read("v2_hud_cpt_takeoff_v1"));

    // The drift the vector shows is the one the heading and the wind on the same glass make at the speed flown: 283 and 304/47 give
    // 2.1 degrees left, 211 and 327/30 give 4 left, 155 and 350/11 give half a degree right.
    [Theory]
    [InlineData("033", "2.1 degrees left")]
    [InlineData("084", "4.0 degrees left")]
    [InlineData("095", "0.5 degrees right")]
    public void The_flight_path_vector_says_its_drift(string recording, string drift) =>
        Assert.Contains($"Flight path vector: {drift}, green", Read("v2_hud_cpt_flight1_" + recording));

    [Fact]
    public void On_the_approach_it_reads_the_parked_target_the_radio_altitude_the_slope_and_the_ils()
    {
        var fast = Read("v2_hud_cpt_flight1_095");   // 259 knots, the approach speed's target far below the tape
        Assert.Contains("Speed target: 132, green", fast);
        Assert.Contains("Approach slope reference: -3.0 degrees, green", fast);
        Assert.Contains("LS: ILS, 111.90, 9.4 NM, green", fast);
        Assert.Contains("Radio altitude: 2500, green", Read("v2_hud_cpt_flight1_183"));
    }

    // A sprite 42 px wide from the vector's own corner of the picture was taken for it: a drift of 5.6 degrees and a bare "2090".
    [Fact]
    public void A_small_sprite_from_the_vectors_corner_is_not_the_flight_path_vector()
    {
        var read = Read("v2_hud_cpt_flight3_app_068");
        Assert.Contains("Flight path vector: 1.5 degrees left, green", read);
        Assert.Contains("Radio altitude: 2090, green", read);
    }

    // Coming onto the scale it is drawn twice, on the tape and parked over it.
    [Fact]
    public void The_selected_altitude_drawn_twice_is_said_once() =>
        Assert.Contains("Selected altitude: 3000, green", Read("v2_hud_cpt_flight3_app_062"));

    // LAND, FLARE and ROLL OUT stand between the vertical and the lateral column: the column the PFD's reader names, on both.
    [Fact]
    public void Flare_is_the_same_column_on_the_hud_and_the_pfd()
    {
        Assert.Contains("FMA lateral: FLARE, green", Read("v2_hud_cpt_flight3_app_139"));
        Assert.Contains("FMA lateral: FLARE, green", A350Pfd.Read(A350Fixtures.OwnOf("v2_unit_inner_left_flight3_app_041.json", "PFD")!));
    }

    [Theory]
    [InlineData("143", "Position: 16R-34L, green")]
    [InlineData("151", "Position: L7, green")]
    public void After_landing_it_says_the_runway_or_taxiway_the_aircraft_is_on(string recording, string position)
    {
        var read = Read("v2_hud_cpt_flight3_app_" + recording);
        Assert.Contains(position, read);
        Assert.DoesNotContain(position["Position: ".Length..], read);
    }

    [Fact(Skip = Flight + ", over a marker beacon")]
    public void A_marker_beacon_says_which()
    {
        var final = Read("v2_hud_cpt_short_final_middle_marker");
        Assert.Contains("Middle marker, green", final);
        Assert.DoesNotContain("MM, green", final);
    }
}
