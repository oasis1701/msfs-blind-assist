using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The FCU display on 2.0.0 (plan v2-04 Task 2): captures of 2026-12-19, on the stand at EDHI (no flight plan, QNH 1013 set) and in
// flight over the North Sea (QNH 995). Its windows are found by the labels the FCU draws over them: 2.0.0 drew the gauge smaller,
// every text at a new place.
public class A350FcuDisplayTests
{
    private static A350DrawCapture Fixture(string name) => A350Fixtures.Capture(name + ".json");
    private static IReadOnlyList<string> Read(string name) => A350GroundDisplays.ReadFcu(Fixture(name));

    private const string CaptainLegends = "Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, TRAF, VOR 2, white";
    private const string FirstOfficerLegends = "First officer EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, TRAF, VOR 2, white";

    // On the stand: SPD 100 KT, HDG 000 (the degree sign drawn), ALT 00100, V/S dashed; both baros QNH 1013.
    [Fact]
    public void Speed_selected_reads()
    {
        Assert.Equal(new[]
        {
            "Speed: 100 knots, white", "Heading: 000 degrees, white", "Altitude: 100, white", "Vertical speed: Dashes, white",
            "Captain baro: QNH 1013, white", "First officer baro: QNH 1013, white", CaptainLegends, FirstOfficerLegends,
        }, Read("v2_fcu_speed_heading_vs"));
        // Level at 8000 ft, 215 kt selected, heading 270 (the sim's 284 to fly to), QNH 995.
        Assert.Equal(new[]
        {
            "Speed: 215 knots, white", "Heading: 270 degrees, white", "Altitude: 8000, white", "Vertical speed: Dashes, white",
            "Captain baro: QNH 0995, white", "First officer baro: QNH 0995, white", CaptainLegends, FirstOfficerLegends,
        }, Read("v2_fcu_flight_selected"));
    }

    // No capture shows a managed target: on the ground with no flight plan a managed push changes nothing.
    [Fact(Skip = "needs a 2.0.0 capture: a managed speed with a flight plan")]
    public void Speed_managed_reads_its_dashes_and_dot()
    {
        // The drawn display shows no managed dot to read: a dashed window reads "Dashes" (the owner, 2026-11-25).
        Assert.Contains("Speed: Dashes, white", Read("v2_fcu_flight_managed_speed"));
    }

    // SPD/MACH pressed: MACH over the window, its figures "010" (on the stand) or "038" (in flight, the sim's Mach 0.380) with the
    // point drawn apart after the first figure.
    [Theory]
    [InlineData("v2_fcu_mach", "Mach: 0.10, white")]
    [InlineData("v2_fcu_flight_mach_vs", "Mach: 0.38, white")]
    public void Mach_reads(string fixture, string mach)
    {
        var lines = Read(fixture);
        Assert.Equal(mach, lines[0]);
        Assert.DoesNotContain(lines, l => l.StartsWith("Speed", StringComparison.Ordinal) || l.StartsWith(".", StringComparison.Ordinal));
    }

    // TRK/FPA pressed: TRK over the window; TRUE/MAG pressed: TRUE beside HDG.
    [Theory]
    [InlineData("v2_fcu_speed_heading_vs", "Heading: 000 degrees, white")]
    [InlineData("v2_fcu_track_fpa", "Track: 000 degrees, white")]
    [InlineData("v2_fcu_true", "Heading: 000 degrees true, white")]
    [InlineData("v2_fcu_flight_fpa", "Track: 323 degrees, white")]
    [InlineData("v2_fcu_flight_mach_vs", "Heading: 318 degrees, white")]
    public void Heading_and_track_read(string fixture, string heading)
    {
        var lines = Read(fixture);
        Assert.Contains(heading, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("TRUE", StringComparison.Ordinal) || l.StartsWith("KT", StringComparison.Ordinal));
    }

    // METER pressed changes no FCU text (the metric altitude is the PFD's): the FCU reads as without it.
    [Fact]
    public void Altitude_reads_in_feet_and_metric()
    {
        Assert.Contains("Altitude: 100, white", Read("v2_fcu_speed_heading_vs"));
        Assert.Contains("Altitude: 8000, white", Read("v2_fcu_flight_selected"));
        Assert.Contains("Altitude: 6000, white", Read("v2_fcu_flight_fpa"));
        Assert.Equal(Read("v2_fcu_speed_heading_vs"), Read("v2_fcu_metric"));
    }

    // In V/S the window draws "-13oo" (its hundreds' zeros the letter o), in FPA "-30" and its point apart (-3.0); dashed, each
    // under its own label.
    [Theory]
    [InlineData("v2_fcu_flight_mach_vs", "Vertical speed: -1300, white")]
    [InlineData("v2_fcu_flight_fpa", "Flight path angle: -3.0, white")]
    [InlineData("v2_fcu_speed_heading_vs", "Vertical speed: Dashes, white")]
    [InlineData("v2_fcu_track_fpa", "Flight path angle: Dashes, white")]
    public void VS_and_FPA_read(string fixture, string vertical)
    {
        var lines = Read(fixture);
        Assert.Contains(vertical, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith(".", StringComparison.Ordinal) || l.StartsWith("FPA", StringComparison.Ordinal));
    }

    // The V/S window's glyph forms read as the numbers they show, as the FCU windows say them ("V/S +1200", "0").
    [Theory]
    [InlineData("+12oo", "Vertical speed: +1200, white")]
    [InlineData("-07oo", "Vertical speed: -700, white")]
    [InlineData("+00oo", "Vertical speed: 0, white")]
    public void The_fcu_reads_its_vertical_speed_as_a_number(string drawn, string read)
    {
        var cap = Fixture("v2_fcu_flight_mach_vs");
        var fcu = A350GroundDisplays.ReadFcu(cap with { Texts = cap.Texts.Select(t => t.Text == "-13oo" ? t with { Text = drawn } : t).ToList() });
        Assert.Contains(read, fcu);
    }

    // Both EFIS control panels' legends are drawn on the FCU, the captain's two rows first; each capture has one of the captain's
    // options on. A key's lit state is not in the draw: with CSTR to TERR on, the legends read the same. Three keys draw what they show:
    // a bearing pointer key its pointer's symbol (the font's glyph string) while off and its navaid ("VOR1") while on, TRAF its TRAF
    // or ID. The state comes from the key's panel row, its variables.
    [Theory]
    [InlineData("v2_fcu_speed_heading_vs", CaptainLegends)]
    [InlineData("v2_fcu_efis_no_option", CaptainLegends)]
    [InlineData("v2_fcu_efis_cstr", CaptainLegends)]
    [InlineData("v2_fcu_efis_wpt", CaptainLegends)]
    [InlineData("v2_fcu_efis_vord", CaptainLegends)]
    [InlineData("v2_fcu_efis_ndb", CaptainLegends)]
    [InlineData("v2_fcu_efis_arpt", CaptainLegends)]
    [InlineData("v2_fcu_efis_wx", CaptainLegends)]
    [InlineData("v2_fcu_efis_terr", CaptainLegends)]
    [InlineData("v2_fcu_efis_traf", "Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, ID, VOR 2, white")]
    [InlineData("v2_fcu_efis_vor1_pointer", "Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR1, WX, TERR, TRAF, VOR 2, white")]
    [InlineData("v2_fcu_efis_vor2_pointer", "Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, TRAF, VOR2, white")]
    public void Both_efis_legends_read(string fixture, string captain)
    {
        var lines = Read(fixture);
        Assert.Contains(captain, lines);
        Assert.Contains(FirstOfficerLegends, lines);
        Assert.DoesNotContain(lines, l => l.Contains("abca", StringComparison.Ordinal) || l.Contains("adee", StringComparison.Ordinal));
        // The owner, 2026-12-20 (check 26): the pointer keys say "VOR 1" and "VOR 2", as the panel rows do, without "symbol".
        Assert.DoesNotContain(lines, l => l.Contains("symbol", StringComparison.Ordinal));
        // The state from the variables, by each key's row: the captain's CSTR on, the first officer's TRAF off; an unread key says none.
        var states = new Dictionary<string, string> { ["EFIS_TSK_1_LEFT"] = "On", ["EFIS_BSK_4_RIGHT"] = "Off" };
        var withState = A350GroundDisplays.ReadFcu(Fixture(fixture), k => states.GetValueOrDefault(k));
        Assert.Contains(captain.Replace("EFIS: CSTR,", "EFIS: CSTR On,", StringComparison.Ordinal), withState);
        Assert.Contains(FirstOfficerLegends.Replace("TRAF,", "TRAF Off,", StringComparison.Ordinal), withState);
    }

    // 2.0.0 darkens a gauge with the fill that closes its draw: over the whole gauge, black, its alpha 1 less the brightness. The FCU
    // display's knob stops at 5 % (L:INI_FCU_DISPLAY_BRT 5, live 2026-12-19): its closing fill has alpha 0.95 and no capture shows it at
    // alpha 1. This draw is that capture with only the closing fill's alpha set to 1: dark. The capture itself is dim, not dark (next test).
    [Fact]
    public void A_dark_fcu_reads_dark()
    {
        var dim = Fixture("v2_fcu_display_brt_zero");
        var closing = dim.Shapes![^1];
        Assert.Equal(0.95f, closing.Colour!.Value.A, 3);
        var dark = dim with { Shapes = dim.Shapes.Take(dim.Shapes.Count - 1).Append(closing with { Colour = closing.Colour.Value with { A = 1 } }).ToList() };
        var panel = IniBuildsA350Definition.DisplayPanels.Single(d => d.Panel == "FCU display");
        Assert.True(IniBuildsA350Definition.DrewDark(panel, dark));
        Assert.False(IniBuildsA350Definition.DrewDark(panel, dim));
        Assert.False(IniBuildsA350Definition.DrewDark(panel, Fixture("v2_fcu_speed_heading_vs")));
    }

    // The FCU display at its knob's 5 % stop still draws all 32 texts under an overlay of alpha 0.95: a dim screen, read in full.
    [Fact]
    public void A_dimmed_fcu_reads_normally()
    {
        Assert.Equal(new[]
        {
            "Speed: 100 knots, white", "Heading: Dashes, white", "Altitude: 100, white", "Vertical speed: Dashes, white",
            "Captain baro: QNH 0995, white", "First officer baro: QNH 0995, white", CaptainLegends, FirstOfficerLegends,
        }, Read("v2_fcu_display_brt_zero"));
    }

    // A bearing pointer key's row reads VOR, ADF or Off (A350ButtonStates.Navaid). On, its legend is its navaid ("VOR1"): said once,
    // never "VOR1 VOR". Off, it draws its pointer's symbol: the key's name ("VOR 1", the owner 2026-12-20) with the row's state.
    [Fact]
    public void A_bearing_pointer_legend_that_is_its_state_is_said_once()
    {
        var states = new Dictionary<string, string> { ["EFIS_BSK_1_LEFT"] = "VOR", ["EFIS_BSK_5_LEFT"] = "Off", ["EFIS_BSK_1_RIGHT"] = "ADF", ["EFIS_BSK_5_RIGHT"] = "Off" };
        var on = A350GroundDisplays.ReadFcu(Fixture("v2_fcu_efis_vor1_pointer"), k => states.GetValueOrDefault(k));
        Assert.Contains("Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR1, WX, TERR, TRAF, VOR 2 Off, white", on);
        Assert.Contains("First officer EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1 ADF, WX, TERR, TRAF, VOR 2 Off, white", on);
        Assert.DoesNotContain(on, l => l.Contains("VOR1 VOR", StringComparison.Ordinal));
        var vor2 = A350GroundDisplays.ReadFcu(Fixture("v2_fcu_efis_vor2_pointer"), k => k == "EFIS_BSK_5_LEFT" ? "VOR" : null);
        Assert.Contains("Captain EFIS: CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, TRAF, VOR2, white", vor2);
    }

    // Review focus: Mach .38, V/S, FPA and QNH in inches (29.92) read with a point, whatever the PC's culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_fcu_reads_invariant_under_de_DE(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var mach = Read("v2_fcu_flight_mach_vs");
            Assert.Contains("Mach: 0.38, white", mach);
            Assert.Contains("Vertical speed: -1300, white", mach);
            Assert.Contains("Flight path angle: -3.0, white", Read("v2_fcu_flight_fpa"));
            var cap = Fixture("v2_fcu_flight_selected");
            var inches = A350GroundDisplays.ReadFcu(cap with { Texts = cap.Texts.Select(t => t.Text == "0995" ? t with { Text = "29.92" } : t).ToList() });
            Assert.Contains("Captain baro: QNH 29.92, white", inches);
            Assert.Contains("First officer baro: QNH 29.92, white", inches);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // Review 2026-10-29 (readers minor 14): no baro reads 0; drawn 0 it is a sim value MSFSBA had not answered yet.
    [Fact]
    public void A_baro_of_zero_on_the_fcu_is_not_available()
    {
        var fcu = Fixture("v2_fcu_speed_heading_vs");
        var zero = A350GroundDisplays.ReadFcu(fcu with { Texts = fcu.Texts.Select(t => t.Text.Trim() == "1013" ? t with { Text = "0" } : t).ToList() });
        Assert.Contains("Captain baro: not available", zero);
        Assert.Contains("First officer baro: not available", zero);
    }
}
