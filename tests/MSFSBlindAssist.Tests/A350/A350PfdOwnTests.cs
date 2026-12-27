using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task 4: the PFD is read on its own screen. Each fixture is the capture of a whole inner
/// unit; the PFD's own capture is the entry of <see cref="A350UnitSplit"/> whose display class is "PFD", in the display's
/// own coordinates, the same on both sides. The expected lists are reviewed line by line against the fixture's texts: every value has its label, nothing is read twice, and a flag drawn in pieces reads whole.</summary>
public class A350PfdOwnTests
{
    private static A350DrawCapture Own(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "PFD")!;

    // The ground captures: the speed from the tape's numerals (rests at its 30 kt floor,
    // as 1.2.8's did), the altitude 475 ft from the tape's label 005 at y 384.7 and the drum's 80 at 386.3, the heading 011 (its
    // scale's labels 72 px for 10 degrees, the index at x 356.0); the parking brake is a memo text. The attitude from the horizon's sky
    // and ground fills (Task 4b, measured in flight within 0.1 degree): their edge 1.8 px above the attitude's centre on the stand.
    private static readonly string[] GroundLines =
    {
        "FMA engagement: 1 FD 2, white",
        "Selected altitude: 100, cyan",
        "Speed: 30 knots or less",
        "Pitch: 0.2 degrees down",
        "Bank: wings level",
        "Slip index: centered, yellow",
        "Selected speed: 100, cyan",
        "Altitude: 475 feet, green",
        "QNH: 1013, cyan",
        "Radio altitude: 0, amber",
        "Heading: 011",
        "Track: 011, green",
        "Parking brake: on",
        "Landing gear: down and locked, green",
        "T.O THS FOR: 41.1 %, white",
    };

    private static readonly string[] UnalignedLines =
    {
        "Parking brake: on",
        "Landing gear: down and locked, green",
        "V/S, red",
        "SPD, red",
        "ATT, red",
        "ALT, red",
        "TCAS, amber",
        "HDG, red",
        "T.O THS FOR: 41.1 %, white",
    };

    [Fact]
    public void The_ground_pfd_reads()
    {
        Assert.Equal(GroundLines, A350Pfd.Read(Own("v2_pfd_cpt_ground")));
        // The scales' numerals (speed tape 040 060 080, pitch ladder 10 20 30, vertical speed 1 2 6, altitude tape 000 005 010) are
        // marks, not values: none is read as a bare number, a vertical speed or a flag.
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_ground")), l => l.StartsWith("Vertical speed", StringComparison.Ordinal));
        // Aligning: speed and altitude alive, the attitude and heading flagged; the flags are the unaligned ones.
        Assert.Equal(new[]
        {
            "FMA engagement: 1 FD 2, white", "Selected altitude: 100, cyan", "Speed: 30 knots or less", "Selected speed: 100, cyan",
            "Altitude: 475 feet, green", "QNH: 1013, cyan", "Parking brake: on", "Landing gear: down and locked, green", "V/S, red", "ATT, red", "TCAS, amber", "HDG, red",
            "T.O THS FOR: 41.1 %, white",
        }, A350Pfd.Read(Own("v2_pfd_cpt_aligning")));
    }

    // Every flag up, no tapes: each flag one line in
    // the reader's flag wording, the amber T C A S one above the other as "TCAS", no tape value and no bare number; both sides the same.
    private static readonly string[] FlagsLines =
    {
        "Parking brake: on",
        "Landing gear: down and locked, green",
        "V/S, red",
        "SPD, red",
        "ATT, red",
        "ALT, red",
        "TCAS, amber",
        "HDG, red",
        "T.O THS FOR: 41.1 %, white",
    };

    [Fact]
    public void The_flags_captures_read_every_flag_as_a_line_on_both_sides()
    {
        Assert.Equal(FlagsLines, A350Pfd.Read(Own("v2_pfd_cpt_flags")));
        Assert.Equal(FlagsLines, A350Pfd.Read(Own("v2_pfd_fo_flags")));
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_flags")), l => l.StartsWith("Speed", StringComparison.Ordinal) || l.StartsWith("Altitude", StringComparison.Ordinal));
        Assert.DoesNotContain(A350Pfd.Read(Own("v2_pfd_cpt_flags")), l => l.Length > 0 && l.All(ch => char.IsDigit(ch) || ch == ',' || ch == ' '));
    }

    // The screen's own altitude, calibrated against the sim's: -330 and -51 below
    // zero (the tape draws NEG, the drum runs the other way), 87 and 498 with the big digits rolling, then 226 to 1036. The sim's own value
    // differs by up to 4 ft after a large step of the setting: the reader says what the screen shows.
    [Theory]
    [InlineData("v2_pfd_cpt_alt_m330", -330)]
    [InlineData("v2_pfd_cpt_alt_m51", -51)]
    [InlineData("v2_pfd_cpt_alt_87_rolling", 87)]
    [InlineData("v2_pfd_cpt_alt_226", 226)]
    [InlineData("v2_pfd_cpt_alt_371", 371)]
    [InlineData("v2_pfd_cpt_alt_498", 498)]
    [InlineData("v2_pfd_cpt_alt_626", 626)]
    [InlineData("v2_pfd_cpt_alt_758", 758)]
    [InlineData("v2_pfd_cpt_alt_1036", 1036)]
    [InlineData("v2_pfd_cpt_ground", 475)]
    public void The_pfd_reads_the_screens_own_altitude(string fixture, int feet)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "en-US", "de-DE", "sv-SE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var lines = A350Pfd.Read(Own(fixture));
                // One altitude line, a plain hyphen-minus below zero (as 1.2.8, the HUD and the standby display write one), no second or
                // wrong hundreds figure from the big digits, no bare number from the drum or the tape.
                Assert.Equal($"Altitude: {feet.ToString(CultureInfo.InvariantCulture)} feet, green", Assert.Single(lines, l => l.StartsWith("Altitude", StringComparison.Ordinal)));
                Assert.DoesNotContain(lines, l => l.All(ch => char.IsDigit(ch) || ch == ',' || ch == '.' || ch == ' ') || l.StartsWith("N, ", StringComparison.Ordinal)
                    || l.StartsWith("E, ", StringComparison.Ordinal) || l.StartsWith("G, ", StringComparison.Ordinal));
            }
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Every_calibration_capture_reads_its_heading_and_the_floor_speed()
    {
        foreach (var f in new[] { "m330", "m51", "87_rolling", "226", "371", "498", "626", "758", "1036" })
        {
            var lines = A350Pfd.Read(Own("v2_pfd_cpt_alt_" + f));
            Assert.Contains("Heading: 011", lines);
            Assert.Contains("Speed: 30 knots or less", lines);
        }
    }

    [Fact]
    public void The_unaligned_pfd_reads_its_flags_whole()
    {
        Assert.Equal(UnalignedLines, A350Pfd.Read(Own("v2_pfd_cpt_unaligned")));
    }

    [Fact]
    public void Both_sides_read_the_same_fixture_the_same()
    {
        // The reader takes no side: the captain's PFD (the left display of its unit) and the first officer's (the right display of
        // its) draw at the same own coordinates, so the same lines, none shifted by half a width.
        Assert.Equal(A350Pfd.Read(Own("v2_pfd_cpt_ground")), A350Pfd.Read(Own("v2_pfd_fo_ground")));
        Assert.Equal(A350Pfd.Read(Own("v2_pfd_cpt_unaligned")), A350Pfd.Read(Own("v2_pfd_fo_unaligned")));
        Assert.Equal(GroundLines, A350Pfd.Read(Own("v2_pfd_fo_ground")));
        Assert.Equal(UnalignedLines, A350Pfd.Read(Own("v2_pfd_fo_unaligned")));
    }

    [Fact]
    public void The_pfd_reads_the_same_under_a_comma_decimal_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "de-DE", "sv-SE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                Assert.Equal(GroundLines, A350Pfd.Read(Own("v2_pfd_cpt_ground")));
                Assert.Equal(UnalignedLines, A350Pfd.Read(Own("v2_pfd_cpt_unaligned")));
            }
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // The service's reading of the captain's PFD from the units' rows and the draw of the unit that shows it.
    private static async Task<A350ScreenReading> Reading(string rows, params (int Obj, string Capture)[] draws)
    {
        var units = new A350ScreenReadTests.Scripted(A350ScreenReadTests.Rows(rows));
        foreach (var (obj, capture) in draws) units.Draws[obj] = A350Fixtures.Capture(capture + ".json");
        using var service = new A350DisplayService(units) { Clock = () => new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc) };
        return Assert.Single((await service.ReadAsync(A350Screen.CaptainPfd))!);
    }

    private const int OuterLeft = 35227616, InnerLeft = 62679968;

    private static async Task<string> WindowText(A350ScreenReading pfd)
    {
        var def = await A350DarkTests.Fed(s => s == A350Screen.CaptainPfd ? pfd : null, (_, _) => null);
        Assert.True(def.TryGetDisplayOverride(A350DarkTests.Panel("Captain PFD").Key, 1, out var text));
        return text;
    }

    [Fact]
    public async Task A_dark_pfd_reads_dark()
    {
        // A unit that answers On whose draw started no display (the cold and dark capture, no Displays entry): dark, from the draw.
        var dark = await Reading("v2_units_ground", (InnerLeft, "v2_pfd_cpt_dark"));
        Assert.True(dark.Dark);
        Assert.Null(dark.Shown);
        Assert.Equal("Captain PFD\r\n" + IniBuildsA350Definition.DarkScreen, await WindowText(dark));
        Assert.Equal("Dark: its screen is off or has no power.", IniBuildsA350Definition.DarkScreen);

        // A unit that is off draws nothing the PFD owns: the same.
        var off = await Reading("v2_units_ground", (InnerLeft, "v2_unit_inner_left_off"));
        Assert.True(off.Dark);

        // A starting unit reads as the foundation made a starting screen read: its self test, never dark.
        var starting = await Reading("v2_units_inner_left_starting", (OuterLeft, "v2_unit_outer_left_inner_left_off"), (InnerLeft, "v2_unit_inner_left_starting"));
        Assert.Equal("On the captain's outer screen.", starting.Said);
        var units = new A350ScreenReadTests.Scripted(A350ScreenReadTests.Rows("v2_units_inner_left_starting").Select(r => r.Ptr == OuterLeft
            ? r with { LeftType = 9, RightType = 9, LeftDisplay = 2652092, RightDisplay = 2652092, LeftClass = "BLANK", RightClass = "BLANK" } : r).ToList());
        units.Draws[InnerLeft] = A350Fixtures.Capture("v2_unit_inner_left_starting.json");
        using var service = new A350DisplayService(units) { Clock = () => DateTime.UtcNow };
        var selfTest = Assert.Single((await service.ReadAsync(A350Screen.CaptainPfd))!);
        Assert.False(selfTest.Dark);
        Assert.Equal("SAFETY TEST IN PROGRESS (MAX 30 SECONDS)", selfTest.Said);
        Assert.Equal("Captain PFD\r\nSAFETY TEST IN PROGRESS (MAX 30 SECONDS)", await WindowText(selfTest));
    }

    [Fact]
    public async Task A_moved_pfd_window_starts_with_its_screen()
    {
        // The captain's PFD on the captain's outer unit: the window's first line, after its name, is where it is (the foundation's words).
        var moved = await Reading("v2_units_inner_left_off", (OuterLeft, "v2_unit_outer_left_inner_left_off"));
        Assert.Equal(A350UnitTables.Elsewhere(A350Screen.CaptainPfd, A350Unit.OuterLeft), moved.Said);
        var text = await WindowText(moved);
        Assert.StartsWith("Captain PFD\r\nOn the captain's outer screen.\r\n", text);
        Assert.Contains("SPD, red", text.Split("\r\n"));
    }
}
