using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The HUD on 2.0.0 (plan v2-04): fitted (L:INI_IS_HUD 1), the captain's combiner deployed (L:INI_HUD_LEFT_STATE 1) on the stand at EDHI,
// live 2026-12-19, both engines at idle, the parking brake set. The sim beside the captures: 0.5 kt indicated, 28 ft indicated on QNH 995,
// magnetic heading 011.1, pitch 0.24 up, bank 0.0, ground speed 0; the FCU at speed 100, heading dashes, altitude 100. All green, its FMA
// in the PFD's columns, its scales' numbers cut off at their ends by the clip. What only flight draws waits for a flight's capture.
public class A350HudTests
{
    private const string Flight = "needs a 2.0.0 capture: the HUD deployed in flight";

    private static IReadOnlyList<string> Read(string fixture) => A350GroundDisplays.ReadHud(A350Fixtures.Capture(fixture + ".json"));

    private static readonly string[] Stand =
    {
        "FMA vertical: ALT, green", "FMA lateral: HDG, green", "FMA engagement: 1 FD 2, green", "Ground speed: 0, green",
        "Speed: 30 knots or less, green", "Speed target: 100, green", "Altitude: 28 feet, green",
        "Flight path vector: on the heading, green", "Selected altitude: 100, green",
        "QNH: 995, green", "Speed scale: 40, 60, green", "Altitude scale: 005, 000, 005, green",
        "Heading: 011, green", "Bank: wings level", "Heading scale: 00, 01, 02, green", "Pitch scale: -5, -10, green",
    };

    // Every line the deployed HUD reads on the stand, against the sim: the speed tape on its 30 kt floor (0.5 kt), the speed target on
    // its filled box (the FCU's 100), the altitude off the tape and drum (28 ft), the selected altitude on the tape at its height (the
    // FCU's 100), the heading off the horizon's labels at the boresight (011.1), wings level (0.0), QNH 995, ground speed 0. The flight
    // path vector (the 1.2.8 sprite, HudElements.png 14,166, found again) is drawn at x 800, the boresight, on the horizon: wings level
    // that is "on the heading" (its drift in flight waits for a flight's capture). Both sides draw the same.
    [Theory]
    [InlineData("v2_hud_cpt_deployed_stand")]
    [InlineData("v2_hud_fo_deployed_stand")]
    public void On_the_stand_it_reads_its_scales_and_values_as_the_sim_has_them(string fixture) =>
        Assert.Equal(Stand, Read(fixture));

    // The pitch is not said: no 2.0.0 capture fixes the horizon's zero (one stand capture fixes no scale).
    [Fact]
    public void It_says_no_pitch_it_cannot_measure() =>
        Assert.DoesNotContain(Read("v2_hud_cpt_deployed_stand"), l => l.StartsWith("Pitch:", StringComparison.Ordinal));

    // DECLUTTER on (the captain's): the tapes, the selected altitude, the pitch ladder and the FMA's ALT and HDG go; the heading scale,
    // QNH, ground speed and the flight directors stay.
    [Fact]
    public void Decluttered_it_reads_less()
    {
        Assert.Equal(new[]
        {
            "FMA engagement: 1 FD 2, green", "Ground speed: 0, green", "Flight path vector: on the heading, green", "QNH: 995, green",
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

    // In flight on 1.2.8 (plan 24, 2026-11-03): the FMA's modes in flight, the wind, the Mach, the V/S, the LS block, V1, the turned
    // horizon's heading and bank, the speed tape's sprites, the guidance cue, the flight path vector's drift, the radio altitude, the
    // approach slope and the marker beacons. Each waits for its 2.0.0 capture, under the fixture name it will have.
    [Fact(Skip = Flight)]
    public void The_fma_reads_by_column_in_flight()
    {
        var lines = Read("v2_hud_cpt_flight_climb");
        Assert.Contains("FMA autothrust: THR DCLB, green", lines);
        Assert.Contains("FMA vertical: OP CLB; ALT, green", lines);
        Assert.Contains("FMA lateral: NAV, green", lines);
        Assert.Contains("FMA engagement: ap1; 1 FD 2; A/THR, green", lines);
    }

    [Fact(Skip = Flight)]
    public void It_reads_speed_altitude_heading_and_wind_in_flight()
    {
        var lines = Read("v2_hud_cpt_flight_level");
        Assert.Contains("Speed: 220 knots, green", lines);
        Assert.Contains("Altitude: 10000 feet, green", lines);
        Assert.Contains("Heading: 271, green", lines);
        Assert.Contains("Wind: 303 / 8, green", lines);
    }

    [Fact(Skip = Flight)]
    public void It_reads_the_mach_the_vertical_speed_and_the_ls_block()
    {
        var lines = Read("v2_hud_cpt_flight_mach_ls");
        Assert.Contains("Mach: 0.603, green", lines);
        Assert.Contains("LS: ILS, 109.90, 0.0 NM, green", lines);
        Assert.Contains(lines, l => l.StartsWith("Vertical speed: ", StringComparison.Ordinal));
    }

    [Fact(Skip = Flight)]
    public void In_a_turn_it_reads_heading_and_bank_off_the_turned_horizon()
    {
        var lines = Read("v2_hud_cpt_flight_turn_right");
        Assert.Contains("Bank: 28 degrees right", lines);
        Assert.DoesNotContain("00, green", lines);
    }

    [Fact(Skip = Flight)]
    public void It_reads_its_pitch_in_flight() =>
        Assert.Contains("Pitch: 2.3 degrees up", Read("v2_hud_cpt_flight_level"));

    [Fact(Skip = Flight)]
    public void It_reads_v1_on_the_takeoff_run() =>
        Assert.Contains("V1: 141, green", Read("v2_hud_cpt_takeoff_v1"));

    [Fact(Skip = Flight)]
    public void It_reads_its_speed_tape_symbols_and_the_guidance_cue()
    {
        var level = Read("v2_hud_cpt_flight_level");
        Assert.Contains("Speed target: 220, green", level);
        Assert.Contains("VFE next: 255, green", level);
        Assert.Contains("Guidance cue: centered on the flight path vector, green", level);
    }

    [Fact(Skip = Flight)]
    public void The_flight_path_vector_says_its_drift() =>
        Assert.Contains("Flight path vector: 1.5 degrees right, green", Read("v2_hud_cpt_flight_drift_right"));

    [Fact(Skip = Flight)]
    public void On_the_approach_it_reads_the_parked_target_the_radio_altitude_and_the_slope()
    {
        var fast = Read("v2_hud_cpt_approach_target_below");
        Assert.Contains("Speed target: 123, green", fast);
        Assert.Contains("Approach slope reference: -3.0 degrees, green", fast);
        Assert.Contains(Read("v2_hud_cpt_approach_radio_altitude"), l => l.StartsWith("Radio altitude: ", StringComparison.Ordinal));
    }

    [Fact(Skip = Flight)]
    public void A_marker_beacon_says_which()
    {
        var final = Read("v2_hud_cpt_short_final_middle_marker");
        Assert.Contains("Middle marker, green", final);
        Assert.DoesNotContain("MM, green", final);
    }
}
