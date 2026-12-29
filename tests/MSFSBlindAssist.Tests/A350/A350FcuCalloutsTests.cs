using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Parity task 9 (2026-10-29): the FCU altitude window and both baro windows speak on their own, as the A300 and
/// the A380 do, in the A380's words. Plan 02 (2026-11-02, in flight): the speed, heading and V/S knobs turned from outside MSFSBA
/// said nothing, where the A380 and the A320 say all four windows; now they do.</summary>
public class A350FcuCalloutsTests
{
    private static Func<string, double?> Read(params (string Name, double Value)[] values)
    {
        var map = values.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out var v) ? v : null;
    }

    private static Func<string, double?> Baro(int side, double mode, double hpaUnit, double mb, double preset = 0, double shown = 0) => Read(
        ($"XMLVAR_Baro{side}_Mode", mode), ($"XMLVAR_Baro_Selector_HPA_{side}", hpaUnit), ($"KOHLSMAN SETTING MB:{side}", mb),
        (A350TypedEntry.PresetVar(side), preset), (A350TypedEntry.PresetVar(side) + "_SHOW", shown));

    [Fact]
    public void The_four_fcu_windows_and_both_baros_speak_on_their_own() =>
        Assert.Equal(new[] { "Speed window", "Heading window", "Altitude window", "V/S window", "Captain baro", "First officer baro" },
            A350FcuCallouts.Speaking);

    // Fix wave of 2026-12-20 (owner checks 53 and 41): a unit change is said by the altimeter sentences where they name the unit, and
    // the other side following a typed QNH to the same setting is no news.
    [Fact]
    public void A_baro_phrase_names_its_unit_unless_standard_or_unread()
    {
        Assert.True(A350FcuCallouts.NamesUnit(A350FcuCallouts.Phrase("Captain baro", Baro(1, 0, 0, 1013.25))));
        Assert.True(A350FcuCallouts.NamesUnit(A350FcuCallouts.Phrase("First officer baro", Baro(2, 3, 1, 1013.25, preset: 1015, shown: 1))));
        Assert.False(A350FcuCallouts.NamesUnit(A350FcuCallouts.Phrase("Captain baro", Baro(1, 3, 1, 1013.25))));
        Assert.False(A350FcuCallouts.NamesUnit(null));
    }

    [Theory]
    [InlineData("Captain altimeter 1015 hectopascals", "First officer altimeter 1015 hectopascals", true)]
    [InlineData("First officer altimeter preset 29.92 inches", "Captain altimeter preset 29.92 inches", true)]
    [InlineData("Captain altimeter standard", "First officer altimeter standard", true)]
    [InlineData("Captain altimeter 1015 hectopascals", "First officer altimeter 1014 hectopascals", false)]
    [InlineData("Captain altimeter 1015 hectopascals", "First officer altimeter preset 1015 hectopascals", false)]
    [InlineData("Captain altimeter 29.92 inches", "First officer altimeter 1013 hectopascals", false)]
    [InlineData(null, "First officer altimeter 1013 hectopascals", false)]
    public void Two_sides_show_the_same_setting_when_their_words_after_the_side_agree(string? one, string other, bool same) =>
        Assert.Equal(same, A350FcuCallouts.SameSetting(one, other));

    [Fact]
    public void An_inches_setting_is_compared_in_invariant_words_under_a_comma_decimal_culture()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string captain = A350FcuCallouts.Phrase("Captain baro", Baro(1, 0, 0, 29.92 * 33.8639))!;
            string firstOfficer = A350FcuCallouts.Phrase("First officer baro", Baro(2, 0, 0, 29.92 * 33.8639))!;
            Assert.Equal("Captain altimeter 29.92 inches", captain);
            Assert.True(A350FcuCallouts.SameSetting(captain, firstOfficer));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    private static Func<string, double?> SpeedWindow(double dial, double dashed = 0, double managed = 0, double preset = 0, double presetIsMach = 0) => Read(
        ("INI_AIRSPEED_DIAL", dial), ("INI_FCU_SPD_DASHED", dashed), ("INI_FCU_SPD_DOT", managed), ("INI_MANAGED_SPEED", managed),
        ("INI_PRESET_DIAL", preset), ("INI_PRESET_DIAL_IS_MACH", presetIsMach));

    [Fact]
    public void A_speed_knob_turned_from_hardware_is_said_in_the_a380s_words()
    {
        Assert.Equal("Speed 251 knots", A350FcuCallouts.Phrase("Speed window", SpeedWindow(251)));
        Assert.Equal("Mach 0.78", A350FcuCallouts.Phrase("Speed window", SpeedWindow(0.78)));
        Assert.Equal("Speed 260 knots, preset", A350FcuCallouts.Phrase("Speed window", SpeedWindow(229, managed: 1, preset: 260)));
        Assert.Equal("Mach 0.80, preset", A350FcuCallouts.Phrase("Speed window", SpeedWindow(229, managed: 1, preset: 0.8, presetIsMach: 1)));
        Assert.Null(A350FcuCallouts.Phrase("Speed window", SpeedWindow(229, dashed: 1, managed: 1)));
        Assert.Null(A350FcuCallouts.Phrase("Speed window", Read(("INI_AIRSPEED_DIAL", 250))));
    }

    private static Func<string, double?> HeadingWindow(double heading, double track = 0, double trkFpa = 0, double dashed = 0, double roll = 2) => Read(
        ("INI_HEADING_DIAL", heading), ("INI_TRK_DIAL", track), ("INI_TRACK_FPA_STATE", trkFpa), ("INI_FCU_HDG_DASHED", dashed),
        ("INI_FCU_HDG_DOT", 0), ("INI_ROLL_MODE", roll));

    [Fact]
    public void A_heading_knob_turned_from_hardware_is_said_in_the_a380s_words()
    {
        Assert.Equal("Heading 271 degrees", A350FcuCallouts.Phrase("Heading window", HeadingWindow(271)));
        Assert.Equal("Heading 005 degrees", A350FcuCallouts.Phrase("Heading window", HeadingWindow(5.6)));
        Assert.Equal("Track 090 degrees", A350FcuCallouts.Phrase("Heading window", HeadingWindow(271, track: 90, trkFpa: 1)));
        Assert.Equal("Heading 300 degrees, preset", A350FcuCallouts.Phrase("Heading window", HeadingWindow(300, roll: 1)));
        Assert.Null(A350FcuCallouts.Phrase("Heading window", HeadingWindow(271, dashed: 1)));
    }

    private static Func<string, double?> VsWindow(double vs, double fpa = 0, double trkFpa = 0, double dashed = 0) => Read(
        ("INI_VVI_DIAL", vs), ("INI_FPA_DIAL", fpa), ("INI_TRACK_FPA_STATE", trkFpa), ("INI_FCU_VS_DASHED", dashed));

    [Fact]
    public void A_vs_knob_turned_from_hardware_is_said_in_the_a380s_words()
    {
        Assert.Equal("Vertical speed -100 feet per minute", A350FcuCallouts.Phrase("V/S window", VsWindow(-100)));
        Assert.Equal("Vertical speed 1500 feet per minute", A350FcuCallouts.Phrase("V/S window", VsWindow(1500)));
        Assert.Equal("Vertical speed 0 feet per minute", A350FcuCallouts.Phrase("V/S window", VsWindow(-0.0)));
        Assert.Equal("FPA -3.0 degrees", A350FcuCallouts.Phrase("V/S window", VsWindow(0, fpa: -3, trkFpa: 1)));
        Assert.Null(A350FcuCallouts.Phrase("V/S window", VsWindow(-100, dashed: 1)));
    }

    [Fact]
    public void The_altitude_window_says_its_feet()
    {
        Assert.Equal("Altitude 12000 feet", A350FcuCallouts.Phrase("Altitude window", Read(("INI_ALTITUDE_DIAL", 12000))));
        Assert.Null(A350FcuCallouts.Phrase("Altitude window", Read()));
    }

    // The A380's words (BaroPhrase): the side, "altimeter", the setting in the side's unit; STD as "standard".
    [Theory]
    [InlineData(1, 1, 1013.25, "Captain altimeter 1013 hectopascals")]
    [InlineData(2, 1, 1015.81, "First officer altimeter 1016 hectopascals")]   // as the PFD draws it (the knob's tooltip floors)
    [InlineData(1, 0, 29.92 * 33.8639, "Captain altimeter 29.92 inches")]
    public void A_baro_on_qnh_says_its_setting_in_its_unit(int side, double unit, double mb, string expected) =>
        Assert.Equal(expected, A350FcuCallouts.Phrase(side == 1 ? "Captain baro" : "First officer baro", Baro(side, 0, unit, mb)));

    [Fact]
    public void A_baro_on_std_says_standard_or_the_preset_it_shows()
    {
        Assert.Equal("Captain altimeter standard", A350FcuCallouts.Phrase("Captain baro", Baro(1, 3, 1, 1013.25)));
        Assert.Equal("Captain altimeter preset 1015 hectopascals", A350FcuCallouts.Phrase("Captain baro", Baro(1, 3, 1, 1013.25, 1015, 1)));
        Assert.Equal("First officer altimeter preset 29.92 inches", A350FcuCallouts.Phrase("First officer baro", Baro(2, 3, 0, 1013.25, 2992, 1)));
        Assert.Null(A350FcuCallouts.Phrase("Captain baro", Read(("XMLVAR_Baro1_Mode", 0))));   // unread: nothing to say
    }

    // The preset's display times out while the baro stays on STD: nobody changed anything.
    [Fact]
    public void A_preset_going_out_of_view_is_quiet()
    {
        Assert.True(A350FcuCallouts.IsQuiet("Captain altimeter preset 1015 hectopascals", "Captain altimeter standard"));
        Assert.False(A350FcuCallouts.IsQuiet("Captain altimeter standard", "Captain altimeter preset 1015 hectopascals"));
        Assert.False(A350FcuCallouts.IsQuiet("Captain altimeter 1013 hectopascals", "Captain altimeter standard"));
        Assert.False(A350FcuCallouts.IsQuiet(null, "Captain altimeter standard"));
    }

    // Plan v2-06 Task 5: on 2.0.0 the baro unit is each EFIS's two-position selector (AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT, _RIGHT).
    // Its own state variable, INI_Baro_Selector_HPA_n_SOUND, is only what the last set wrote; the aircraft then puts the position on
    // XMLVAR_Baro_Selector_HPA_n (1 hPa, 0 in Hg), the unit the FCU's baro window shows.
    // The call-out says the setting in the unit the selector put on, and a press of either selector is matched to its
    // side's baro for the echo.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_baro_unit_callout_follows_the_selector(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var selectors = A350ControlMap.Load().Controls.Where(c => c.Id.Contains("QNH_UNIT_SELECTOR", StringComparison.Ordinal))
                .OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
            Assert.Equal(new[] { "AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT", "AIRLINER_EFIS_QNH_UNIT_SELECTOR_RIGHT" }, selectors.Select(c => c.Id));
            foreach (var (control, side, window, who) in new[]
                     { (selectors[0], 1, "Captain baro", "Captain"), (selectors[1], 2, "First officer baro", "First officer") })
            {
                Assert.Equal(window, A350FcuCallouts.UnitButtonWindow(control.Id));
                Assert.Equal($"L:INI_Baro_Selector_HPA_{side}_SOUND", control.StateVar);
                // The selector's own variable disagreeing (a set the aircraft has not followed yet) changes nothing said.
                Func<string, double?> At(double unit, double selectorSound) => Read(($"XMLVAR_Baro{side}_Mode", 0),
                    ($"XMLVAR_Baro_Selector_HPA_{side}", unit), ($"KOHLSMAN SETTING MB:{side}", 1020), ($"INI_Baro_Selector_HPA_{side}_SOUND", selectorSound));
                Assert.Equal($"{who} altimeter 1020 hectopascals", A350FcuCallouts.Phrase(window, At(1, 0)));
                Assert.Equal($"{who} altimeter 30.12 inches", A350FcuCallouts.Phrase(window, At(0, 1)));
            }
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Numbers_read_the_same_in_every_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Altitude 12000 feet", A350FcuCallouts.Phrase("Altitude window", Read(("INI_ALTITUDE_DIAL", 12000))));
            Assert.Equal("Captain altimeter 29.92 inches", A350FcuCallouts.Phrase("Captain baro", Baro(1, 0, 0, 29.92 * 33.8639)));
            Assert.Equal("Mach 0.78", A350FcuCallouts.Phrase("Speed window", SpeedWindow(0.78)));
            Assert.Equal("FPA -3.0 degrees", A350FcuCallouts.Phrase("V/S window", VsWindow(0, fpa: -3, trkFpa: 1)));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}
