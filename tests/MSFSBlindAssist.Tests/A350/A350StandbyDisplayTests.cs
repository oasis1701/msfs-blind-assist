using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The gauges that are no display units, on 2.0.0 (plan v2-04 Task 3): the RMP display line, the standby flight and navigation
// displays, the BAT display and the HUD. Captures of 2026-12-19: on the stand at EDHI (engines running, IRS aligned, no flight plan,
// the PFD reading heading 011) and level at 8000 ft over the North Sea (215 kt, heading 284, pitch 3.5 up, wings level, QNH 995).
public class A350StandbyDisplayTests
{
    private static A350DrawCapture Fixture(string name) => A350Fixtures.Capture(name + ".json");
    private static IReadOnlyList<string> Sfd(string name) => A350GroundDisplays.ReadSfd(Fixture(name));
    private static A350DisplayPanel Panel(string name) => IniBuildsA350Definition.DisplayPanels.Single(d => d.Panel == name);

    [Fact]
    public void An_rmp_reads_each_radio_active_and_standby()
    {
        var rmp = A350GroundDisplays.ReadRmp(Fixture("v2_rmp1_vhf"));
        Assert.Contains("VHF1: active 122.800, white; standby 123.450, cyan; selected to transmit, green", rmp);
        Assert.Contains("VHF2: active 121.500, white; standby 124.850, white", rmp);
        Assert.Contains("VHF3: active DATA, white; standby 121.500, white", rmp);
        Assert.Contains("SQUAWK : 2000, white", rmp);
    }

    // The overhead BAT display: seven-segment digits with the decimal point drawn apart ("280" and "." for 28.0 V), at the selector's
    // positions 0, 1, 3 and 4, each the voltage of the battery it picks.
    [Theory]
    [InlineData("v2_bat_0", "Battery voltage: 28.0 V, grey")]
    [InlineData("v2_bat_1", "Battery voltage: 28.4 V, grey")]
    [InlineData("v2_bat_3", "Battery voltage: 27.9 V, grey")]
    [InlineData("v2_bat_4", "Battery voltage: 28.3 V, grey")]
    public void The_bat_display_reads_the_selected_battery_voltage(string fixture, string voltage) =>
        Assert.Equal(new[] { voltage }, A350GroundDisplays.ReadBat(Fixture(fixture)));

    // At the selector's position 2 the BAT display draws its background alone: a blank display, which keeps its own words, never "Dark".
    [Fact]
    public void The_bat_display_at_off_is_blank_not_dark()
    {
        var off = Fixture("v2_bat_2_off");
        Assert.Equal(new[] { "Battery voltage display: blank" }, A350GroundDisplays.ReadBat(off));
        Assert.False(IniBuildsA350Definition.DrewDark(Panel("BAT display"), off));
        Assert.True(A350GroundDisplays.DrewBackgroundOnly(off));
    }

    // The HUD is fitted (L:INI_IS_HUD 1); with the captain's combiner stowed (L:INI_HUD_LEFT_STATE 0, live 2026-12-19) it draws one black
    // fill over the whole gauge and nothing else: dark. Deployed (state 1) it draws its symbology (A350HudTests), not dark.
    [Fact]
    public void A_stowed_hud_reads_dark()
    {
        Assert.True(IniBuildsA350Definition.DrewDark(Panel("Captain HUD display"), Fixture("v2_hud_cpt_stowed")));
        Assert.False(IniBuildsA350Definition.DrewDark(Panel("Captain HUD display"), Fixture("v2_hud_cpt_deployed_stand")));
        Assert.False(IniBuildsA350Definition.DrewDark(Panel("First Officer HUD display"), Fixture("v2_hud_fo_deployed_stand")));
    }

    // The five dark v2 draws stay dark: a closing opaque overlay over something drawn (more than one shape), or one whole-gauge fill
    // alone, which is the background alone and no overlay. The BAT display's panel keeps "blank" (above).
    [Theory]
    [InlineData("v2_rmp1_brt_off", "overlay")]
    [InlineData("v2_pfd_cpt_dark", "overlay")]
    [InlineData("v2_unit_inner_left_off", "overlay")]
    [InlineData("v2_hud_cpt_stowed", "background")]
    [InlineData("v2_bat_2_off", "background")]
    public void Every_dark_v2_draw_is_dark_by_one_rule(string fixture, string rule)
    {
        var cap = Fixture(fixture);
        Assert.Equal(rule == "overlay", A350GroundDisplays.DrewDarkOverlay(cap));
        if (rule == "background") Assert.True(A350GroundDisplays.DrewBackgroundOnly(cap));
    }

    // The standby flight display blanked by its MODE key draws a clear background alone: dark.
    [Fact]
    public void A_standby_flight_display_blanked_by_its_mode_key_reads_dark()
    {
        Assert.True(IniBuildsA350Definition.DrewDark(Panel("Standby flight display"), Fixture("v2_isis1_after_mode_key")));
        Assert.False(IniBuildsA350Definition.DrewDark(Panel("Standby flight display"), Fixture("v2_sfd_ground")));
    }

    // The standby navigation display is not fitted to the captured aircraft (L:INI_OPTION_FO_ISIS 0; the tablet's Settings page,
    // Equipment: "Standby Nav Display: Covered", the livery's choice): its gauge draws nothing at all, also with both engines running.
    // A gauge that draws nothing reads dark; its window says first that the unit is not fitted (A350StandbyWindowsTests).
    [Fact]
    public void The_standby_navigation_display_not_fitted_draws_nothing()
    {
        var snd = Fixture("v2_snd_ground_empty");
        Assert.Empty(snd.Texts);
        Assert.Empty(snd.Shapes ?? Array.Empty<DrawnShape>());
        Assert.True(IniBuildsA350Definition.DrewDark(Panel("Standby navigation display"), snd));
    }

    // Every line of these readers says what it is: a tape's or a scale's figure is never read as a bare number.
    [Theory]
    [InlineData("v2_rmp1_vhf")]
    [InlineData("v2_rmp2_vhf")]
    [InlineData("v2_rmp3_vhf")]
    [InlineData("v2_rmp1_hf")]
    [InlineData("v2_rmp1_sqwk")]
    [InlineData("v2_rmp1_menu")]
    [InlineData("v2_rmp1_nav")]
    [InlineData("v2_sfd_ground")]
    [InlineData("v2_isis1_sfd_ground")]
    [InlineData("v2_sfd_flight_level_8000")]
    [InlineData("v2_snd_ground_empty")]
    [InlineData("v2_isis_menu_spd_bug_100")]
    [InlineData("v2_isis_menu_alt_bug_300")]
    [InlineData("v2_isis_menu_meters_on")]
    [InlineData("v2_isis_menu_baro_unit_hpa")]
    [InlineData("v2_isis_meters")]
    [InlineData("v2_isis_fix")]
    [InlineData("v2_isis_alt_bug_qnh_inches")]
    [InlineData("v2_snd_ground")]
    [InlineData("v2_snd_menu_edit_fix")]
    [InlineData("v2_snd_menu_insert_next")]
    [InlineData("v2_snd_menu_clear_confirm")]
    [InlineData("v2_snd_entry_lat_degrees")]
    [InlineData("v2_snd_entry_confirm")]
    [InlineData("v2_snd_from_and_fix")]
    [InlineData("v2_isis_fix_bearing")]
    [InlineData("v2_snd_plan_to")]
    [InlineData("v2_snd_plan_three_waypoints")]
    [InlineData("v2_snd_menu_insert_after_plan")]
    [InlineData("v2_bat_0")]
    [InlineData("v2_bat_2_off")]
    [InlineData("v2_hud_cpt_stowed")]
    [InlineData("v2_hud_cpt_deployed_stand")]
    [InlineData("v2_hud_cpt_deployed_stand_declutter")]
    [InlineData("v2_hud_cpt_deployed_stand_xwind")]
    [InlineData("v2_hud_fo_deployed_stand")]
    [InlineData("v2_rmp1_brt_off")]
    [InlineData("v2_fcu_speed_heading_vs")]
    [InlineData("v2_fcu_flight_selected")]
    [InlineData("v2_fcu_flight_mach_vs")]
    [InlineData("v2_fcu_flight_fpa")]
    [InlineData("v2_fcu_mach")]
    [InlineData("v2_fcu_track_fpa")]
    [InlineData("v2_fcu_true")]
    [InlineData("v2_fcu_metric")]
    [InlineData("v2_fcu_efis_traf")]
    [InlineData("v2_fcu_efis_vor1_pointer")]
    [InlineData("v2_fcu_efis_vor2_pointer")]
    [InlineData("v2_fcu_display_brt_zero")]
    public void No_v2_fixture_of_these_reads_a_bare_number(string fixture)
    {
        var cap = Fixture(fixture);
        var lines = cap.Gauge switch
        {
            "FCU" => A350GroundDisplays.ReadFcu(cap),
            "RMP" => A350GroundDisplays.ReadRmp(cap),
            "SFD" or "ISIS" => A350GroundDisplays.ReadSfd(cap),
            "SND" => A350GroundDisplays.ReadSnd(cap),
            "BAT" => A350GroundDisplays.ReadBat(cap),
            "HUD" => A350GroundDisplays.ReadHud(cap),
            _ => throw new InvalidOperationException(cap.Gauge),
        };
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"^[-+]?[\d.]+(, \w+)?$"));
    }

    // On the stand: the speed tape on its 30 kt floor, the altitude as its tape ("005") and drum ("5" and "20") show it with 1013 set
    // while the day's QNH was lower (995 in the flight that followed), the attitude, the baro, the heading the PFD reads (011), position
    // and its source.
    [Theory]
    [InlineData("v2_sfd_ground")]
    [InlineData("v2_isis1_sfd_ground")]
    public void The_standby_flight_display_reads_its_tapes_attitude_baro_heading_and_position(string fixture)
    {
        Assert.Equal(new[]
        {
            "Speed: 30 knots or less", "Altitude: 526 feet", "Pitch: 0.2 degrees down", "Bank: wings level", "Baro: 1013, cyan", "Heading: 011",
            "Heading source: IR3, white", "Position: N53 32.3 E009 49.4, green", "Position source: GPIR3, white",
        }, Sfd(fixture));
    }

    // Review 2026-10-29: the SFD's tapes, read as the PFD's: the labels nearest the window's text line (y 132.5); speed labels every
    // 20 kt 44 px apart (x 42), the altitude tape's hundreds 70 px per 500 ft (x 243), the drum's tens 26 px per 20 ft (x 259, green).
    // Level at 8000 ft and 215 kt (the sim's 8001 and 215.2).
    [Fact]
    public void In_flight_the_standby_tapes_read_from_their_labels()
    {
        var sfd = Sfd("v2_sfd_flight_level_8000");
        Assert.Equal("Speed: 215 knots", sfd[0]);
        Assert.Equal("Altitude: 8001 feet", sfd[1]);
    }

    // The SFD's attitude is its pitch ladder (labels every 10 degrees 49 px apart, each 8 px under its line, turned by the bank), its
    // heading the scale read at its index (x 142): level at 8000 ft the sim's pitch 3.5 up, bank -0.1 to 0.2, heading 284.1.
    [Fact]
    public void The_standby_flight_display_reads_pitch_bank_and_heading_in_flight()
    {
        var sfd = Sfd("v2_sfd_flight_level_8000");
        Assert.Equal(new[] { "Pitch: 3.5 degrees up", "Bank: wings level" }, sfd.Skip(2).Take(2));
        Assert.Contains("Heading: 284", sfd);
        Assert.Contains("Baro: 995, cyan", sfd);
    }

    // The flight to OTHH, 2026-12-24. The PFD of the same moment (3880 ft, 177 kt, heading 290) has 11.8 up and 12 left; the climb is level.
    [Theory]
    [InlineData("v2_sfd_flight1_008", "Pitch: 7.5 degrees up", "Bank: wings level")]
    [InlineData("v2_sfd_doh_turn_left", "Pitch: 11.8 degrees up", "Bank: 12 degrees left")]
    [InlineData("v2_sfd_flight3_app_005", "Pitch: 2.1 degrees up", "Bank: 23 degrees right")]
    public void The_standby_flight_display_reads_pitch_and_bank_from_its_ladder(string fixture, string pitch, string bank) =>
        Assert.Equal(new[] { pitch, bank }, Sfd(fixture).Skip(2).Take(2));

    // The Mach number, drawn bottom left where the LS block stands on an approach: 218 kt at 22200 ft.
    [Fact]
    public void The_standby_flight_display_names_its_mach_number()
    {
        var sfd = Sfd("v2_sfd_flight1_008");
        Assert.Contains("Mach: 0.50, green", sfd);
        Assert.DoesNotContain(sfd, l => l.StartsWith("LS:", StringComparison.Ordinal));
    }

    // In a turn a ladder label crossing the heading scale's row is no heading label.
    [Fact]
    public void In_a_right_turn_the_heading_reads_from_its_own_labels() =>
        Assert.Contains("Heading: 331", Sfd("v2_sfd_flight3_app_005"));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_standby_attitude_and_heading_hold_in_a_comma_decimal_culture(string name)
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            var sfd = Sfd("v2_sfd_flight_level_8000");
            Assert.Contains("Pitch: 3.5 degrees up", sfd);
            Assert.Contains("Heading: 284", sfd);
            Assert.Contains("Speed: 215 knots", sfd);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    // Review 2026-10-29 (readers minor 14): no baro reads 0; drawn 0 it is a sim value MSFSBA had not answered yet.
    [Fact]
    public void A_baro_of_zero_on_the_standby_display_is_not_available()
    {
        var sfd = Fixture("v2_sfd_ground");
        var standby = A350GroundDisplays.ReadSfd(sfd with { Texts = sfd.Texts.Select(t => t.Text.Trim() == "1013" ? t with { Text = "0" } : t).ToList() });
        Assert.Contains("Baro: not available", standby);
        Assert.DoesNotContain("Baro: 0, cyan", standby);
    }

    // The SND on the stand: standing still, the rose turned to 030.
    [Fact]
    public void The_standby_navigation_display_reads_its_heading_on_the_stand()
    {
        var snd = A350GroundDisplays.ReadSnd(Fixture("v2_snd_ground"));
        Assert.Contains("Ground speed: 0, green", snd);
        Assert.Contains("Heading source: IR3, white", snd);
        Assert.Contains("Heading: 030, white", snd);
        Assert.DoesNotContain(snd, l => l is "27, white" or "0, white");
    }

    // The SFD's LS block (the source over the frequency, magenta) and its LS deviations, two small magenta fills parked at full scale.
    // On the final to OTHH 34L (2026-12-25).
    [Fact]
    public void The_standby_flight_display_reads_its_ls_block_and_deviations()
    {
        var sfd = Sfd("v2_isis_ils_final");
        Assert.Contains("LS: ILS, 111.90, magenta", sfd);
        Assert.Contains("Localizer: 0.2 dots left of localizer", sfd);
        Assert.Contains("Glideslope: 0.1 dots below glideslope", sfd);
    }

    // The marker parked at the scale's left end, before the turn onto the final: the localizer lies to the left, and its side is said.
    [Fact]
    public void A_parked_standby_deviation_says_its_side()
    {
        var sfd = Sfd("v2_isis_ils_loc_off_scale");
        Assert.Contains("Localizer: more than 2 dots right of localizer", sfd);
        Assert.Contains("Glideslope: 0.8 dots above glideslope", sfd);
    }

    // With nothing received the marker rests at the same end, and naming a side would send the pilot the wrong way: on the stand, and with
    // every IR failed (their PFDs draw no diamond and say nothing).
    [Theory]
    [InlineData("irs_failed")]
    [InlineData("below_zero")]
    [InlineData("far_below_zero")]
    public void A_standby_marker_at_rest_with_no_signal_names_no_side(string name)
    {
        var sfd = Sfd("v2_isis_" + name);
        Assert.Contains("Localizer: off scale or no signal", sfd);
        Assert.DoesNotContain(sfd, l => l.StartsWith("Glideslope", StringComparison.Ordinal));
    }

    // The SND: its ground speed, heading source, position and the heading read off its rose (labels every 30 degrees at radius 70).
    [Fact]
    public void The_standby_navigation_display_reads_its_heading_position_and_ground_speed()
    {
        var snd = A350GroundDisplays.ReadSnd(Fixture("v2_snd_cruise"));
        Assert.Equal(new[]
        {
            "Ground speed: 426, green", "Heading source: IR3, white", "Heading: 246, white", "Position: N25 40.5 E054 55.4, green",
            "Position source: GPIR3, white",
        }, snd);
    }
}
