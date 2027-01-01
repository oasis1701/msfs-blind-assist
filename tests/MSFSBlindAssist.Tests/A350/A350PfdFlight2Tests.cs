using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task F1: the captain's PFD on the flight from EDHI to EDDB (2026-12-19), whose window and call-outs read a handful
/// of texts as raw "text, color" lines. Each fixture
/// <c>v2_pfd_cpt_flight2_&lt;state&gt;</c> is the captain's inner unit as the display service read it; the simulator's own values at that
/// moment are quoted beside each test.</summary>
public class A350PfdFlight2Tests
{
    internal static A350DrawCapture Own(string state) => A350Fixtures.OwnOf($"v2_pfd_cpt_flight2_{state}.json", "PFD")!;

    internal static IReadOnlyList<string> Read(string state) => A350Pfd.Read(Own(state));

    /// <summary>Every capture copied from the flight.</summary>
    public static readonly string[] States =
    {
        "ready_for_takeoff", "lined_up_trim_set", "mach_selected", "approach_flaps1", "final_full_158kt", "final_gs_loc", "stopped_on_runway",
    };

    // On the runway before take-off (g00): "T.O THS", "FOR" in white, the trim's figure in amber (the stabilizer set for 41.1 % against the
    // FMS's 26.4 %: T.O CONFIG said PITCH TRIM/FMS/CG DISAGREE) and its "%" in cyan, drawn as five texts: said as one line, the cockpit's
    // words, in the figure's color.
    [Fact]
    public void The_take_off_trim_reminder_is_one_line()
    {
        var lines = Read("ready_for_takeoff");
        Assert.Equal("T.O THS FOR: 41.1 %, amber", Assert.Single(lines, l => l.Contains("THS", StringComparison.Ordinal)));
        Assert.Single(lines, l => l.Contains("41.1", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("%, cyan", StringComparison.Ordinal));
    }

    // The figure's color is the reminder's: amber while the trim disagrees (g00), green once trimmed to 26.3 % (g01, T.O CONFIG NORMAL),
    // white after the landing (i04).
    [Theory]
    [InlineData("ready_for_takeoff", "T.O THS FOR: 41.1 %, amber")]
    [InlineData("lined_up_trim_set", "T.O THS FOR: 26.3 %, green")]
    [InlineData("stopped_on_runway", "T.O THS FOR: 41.1 %, white")]
    public void The_trim_reminder_keeps_its_value_color(string state, string line) =>
        Assert.Equal(line, Assert.Single(Read(state), l => l.StartsWith("T.O THS FOR", StringComparison.Ordinal)));

    // The magenta figure beside the trim scale (the FMS's 26.4 %, the CG the trim is checked against) moves with the scale (y 810 in g00,
    // 892 in g01, in the reminder's row): its own labelled line, never joined to the reminder.
    [Theory]
    [InlineData("ready_for_takeoff")]
    [InlineData("lined_up_trim_set")]
    public void The_fms_cg_beside_the_trim_scale_is_its_own_line(string state)
    {
        var lines = Read(state);
        Assert.Equal("FMS CG: 26.4 %, magenta", Assert.Single(lines, l => l.Contains("26.4", StringComparison.Ordinal)));
    }

    // The landing system's type, "ILS" in magenta at (550, 600), names the LS block's type: it leads the LS line, never a line alone.
    [Theory]
    [InlineData("approach_flaps1", "LS: ILS, 109.70, magenta")]
    [InlineData("final_full_158kt", "LS: ILS, 109.70, 19.4 NM, magenta")]
    [InlineData("final_gs_loc", "LS: ILS, 109.70, 11.8 NM, magenta")]
    [InlineData("stopped_on_runway", "LS: 109.70, magenta")]   // no type drawn
    public void The_landing_system_type_joins_the_ls_line(string state, string line)
    {
        var lines = Read(state);
        Assert.Equal(line, Assert.Single(lines, l => l.StartsWith("LS: ", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, l => l.StartsWith("ILS", StringComparison.Ordinal));
    }

    // In G/S and LOC (i03) the selected altitude's symbol on the tape is drawn white: "4000" at (676, 360), about 96 ft above the drum's
    // 3913 ft (0.35 px a foot), the FCU's 4000 (the sim 3906 to 3982 ft). With ALT and G/S armed (i02) the same symbol is cyan.
    [Theory]
    [InlineData("final_gs_loc", "Selected altitude: 4000, white")]
    [InlineData("final_full_158kt", "Selected altitude: 4000, cyan")]
    public void A_white_selected_altitude_is_still_the_selected_altitude(string state, string line)
    {
        var lines = Read(state);
        Assert.Equal(line, Assert.Single(lines, l => l.StartsWith("Selected altitude", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, l => l.StartsWith("4000", StringComparison.Ordinal));
    }

    /// <summary>A capture without its flap position's text: what the PFD draws once the flaps are up on the ground, the white S and F
    /// left on their own.</summary>
    internal static A350DrawCapture FlapsUp(A350DrawCapture cap) =>
        cap with { Texts = cap.Texts.Where(t => !(t.X < 330 && t.Y >= 900 && t.Text.Trim() is "1+F" or "1" or "2" or "3" or "FULL")).ToList() };

    // The slat and flap indicator's own letters, a white "S" at (46, 919) and "F" at (255, 1000), are labels the "Flaps" line covers:
    // never a line, also once the position is gone (the flaps up after the landing).
    [Fact]
    public void The_flap_indicators_letters_are_not_lines()
    {
        foreach (var lines in new[] { Read("approach_flaps1"), Read("stopped_on_runway"), A350Pfd.Read(FlapsUp(Own("stopped_on_runway"))) })
            Assert.DoesNotContain(lines, l => l.Split(", ")[0].Trim() is "S" or "F");
        Assert.Equal("Flaps: 1+F, green", Assert.Single(Read("approach_flaps1"), l => l.StartsWith("Flaps", StringComparison.Ordinal)));
        Assert.DoesNotContain(A350Pfd.Read(FlapsUp(Own("stopped_on_runway"))), l => l.StartsWith("Flaps", StringComparison.Ordinal));
    }

    // At 198 kt with flaps 1+F (i01) the tape's green "S" is drawn at (151, 632), 47 px below the tape's window (its bottom at y 585): about
    // 149 kt by the tape's numerals, where the draw itself clips it. Off the scale below, as the other markers there, it is not read, and
    // its letter is no line either.
    [Fact]
    public void The_s_speed_marker_is_read()
    {
        var cap = Own("approach_flaps1");
        var letter = Assert.Single(cap.Texts, t => t.Text.Trim() == "S" && Math.Abs(t.X - 151) <= 3);
        Assert.True(letter.Clipped);
        Assert.Equal<(double, int)?>((0, -1), A350Pfd.TapeSymbol(cap, A350Pfd.SSpeed));
        var lines = Read("approach_flaps1");
        Assert.DoesNotContain(lines, l => l.StartsWith(A350Pfd.SSpeed, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("S,", StringComparison.Ordinal));
        Assert.Contains("Speed: 198 knots", lines);   // the sim 198.4 to 198.9 kt
    }

    // In Mach mode (h08: the FCU at Mach 0.52, the FMA MACH, the sim 221.5 kt and Mach 0.517) the PFD draws the selected speed's triangle at
    // 222 kt on the tape and no Mach target figure: the only Mach it draws is the aircraft's own, ".517" green under the tape.
    [Fact]
    public void The_speed_target_in_mach_mode_reads_what_is_drawn()
    {
        var lines = Read("mach_selected");
        Assert.Contains("FMA autothrust: MACH, green", lines);
        Assert.Equal("Selected speed: 222, cyan", Assert.Single(lines, l => l.StartsWith("Selected speed", StringComparison.Ordinal)
            || l.StartsWith("Speed target", StringComparison.Ordinal)));
        Assert.Equal("Mach: 0.517, green", Assert.Single(lines, l => l.StartsWith("Mach", StringComparison.Ordinal)));
        Assert.DoesNotContain(Own("mach_selected").Texts, t => t.ColourName == "cyan" && t.Text.Contains(".5", StringComparison.Ordinal));
    }

    // Off the tape the target is its figure, in Mach mode the Mach number (Mach 0.62 selected in cruise, 2026-12-27). A managed one has the
    // same place in magenta (recoloured here).
    [Fact]
    public void A_mach_target_off_the_tape_reads_as_mach()
    {
        var own = A350Fixtures.OwnOf("v2_pfd_cpt_mach_selected_off_scale.json", "PFD")!;
        Assert.Contains("Selected speed: Mach 0.62, cyan", A350Pfd.Read(own));
        var magenta = Own("approach_flaps1").Texts.First(t => t.ColourName == "magenta");
        var managed = own with { Texts = own.Texts.Select(t => t.Text.Trim() == "0.62" ? t with { Colour = magenta.Colour } : t).ToList() };
        Assert.Contains("Speed target: Mach 0.62, magenta", A350Pfd.Read(managed));
    }

    // The figure stops at 99: the MFD beside it read VERT DEV -9999 FT.
    [Fact]
    public void A_linear_deviation_of_99_is_that_or_more()
    {
        var own = Own("approach_flaps1");
        Assert.Contains("Linear deviation: 9900 feet or more below the profile, green",
            A350Pfd.Read(own with { Texts = own.Texts.Select(t => t.Text.Trim() == "28" && t.ColourName == "green" ? t with { Text = "99" } : t).ToList() }));
    }

    // Level at an altitude below the vertical profile (i01 ALT CST at 6000 with DES armed; i02 ALT at 4000 with G/S armed) the PFD draws a
    // green half dot at the altitude tape's top edge (x 585 to 603, y 179 to 188: the profile above the tape) and a green figure beside it
    // at (580, 186): "28", "07". Read as the linear deviation, in feet: the figure is hundreds (level at 2500 ft on the approach to OTHH 34R,
    // 2026-12-27, "05" at 10.0 NM gave way at 9.8 NM to the dot on the tape, 497 feet off).
    [Theory]
    [InlineData("approach_flaps1", "Linear deviation: 2800 feet below the profile, green")]
    [InlineData("final_full_158kt", "Linear deviation: 700 feet below the profile, green")]
    public void The_linear_deviation_off_the_scale_reads_its_figure(string state, string line)
    {
        var lines = Read(state);
        Assert.Equal(line, Assert.Single(lines, l => l.StartsWith("Linear deviation", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, l => l is "28, green" or "07, green");
        Assert.DoesNotContain(Read("final_gs_loc"), l => l.StartsWith("Linear deviation", StringComparison.Ordinal));   // on the glide slope
    }

    /// <summary>A labelled line: "label: value…", or a message of words (a flag such as "AP OFF, red"), never a bare figure or letter in
    /// its color. The localizer's and glideslope's deviation lines are the reader's own sentences with no label, by the owner's word
    /// (2026-12-21, <see cref="A350PfdDeviation"/>): each ends in its beam's name, never a raw text of the display.</summary>
    private static bool Labelled(string line) =>
        line.Contains(": ", StringComparison.Ordinal)
        || A350PfdDeviation.IsLocalizer(line) || A350PfdDeviation.IsGlideslope(line)
        || A350PfdFlagAnnouncer.IsFlag(line) && line.Split("; ").All(p => p[..p.LastIndexOf(", ", StringComparison.Ordinal)] is var words
            && !words.Any(char.IsDigit) && words.Split(' ').All(w => w.Length > 1));

    [Fact]
    public void No_flight2_capture_reads_a_raw_line()
    {
        var files = Directory.GetFiles(A350Fixtures.Dir, "v2_pfd_cpt_flight2_*.json").Select(Path.GetFileName).ToList();
        Assert.Equal(States.Length, files.Count);
        foreach (var state in States)
            foreach (var line in Read(state))
                Assert.True(Labelled(line), $"{state}: \"{line}\" is a raw line");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_trim_reminder_reads_the_same_under_a_comma_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Contains("T.O THS FOR: 41.1 %, amber", Read("ready_for_takeoff"));
            Assert.Contains("T.O THS FOR: 26.3 %, green", Read("lined_up_trim_set"));
            Assert.Contains("FMS CG: 26.4 %, magenta", Read("lined_up_trim_set"));
            Assert.Contains("LS: ILS, 109.70, 19.4 NM, magenta", Read("final_full_158kt"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
