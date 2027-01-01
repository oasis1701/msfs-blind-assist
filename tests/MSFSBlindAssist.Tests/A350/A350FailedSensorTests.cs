using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The flying displays with their sensors failed or aligning, and below zero feet: recorded at OTHH's gate C6 on 2026-12-25 with every ADR,
/// every IR or the whole navigation group of the tablet's failures active, on the batteries alone, and with the QNH set to 1012 and 1000
/// at a true 1023 hPa.
/// </summary>
public class A350FailedSensorTests
{
    private static IReadOnlyList<string> Pfd(string name) => A350Pfd.Read(A350Fixtures.OwnOf($"v2_pfd_{name}.json", "PFD")!);
    private static IReadOnlyList<string> Hud(string name) => A350GroundDisplays.ReadHud(A350Fixtures.Capture($"v2_hud_{name}.json"));
    private static IReadOnlyList<string> Isis(string name) => A350GroundDisplays.ReadSfd(A350Fixtures.Capture($"v2_isis_{name}.json"));
    private static string Altitude(IEnumerable<string> lines) => Assert.Single(lines, l => l.StartsWith("Altitude: ", StringComparison.Ordinal));

    // The tapes' labels carry no sign and the drums turn the other way: 1012 hPa read 40 ft on the HUD, 1000 hPa over 400 above.
    [Theory]
    [InlineData("below_zero", -265, -258)]
    [InlineData("far_below_zero", -596, -588)]
    public void Below_zero_every_display_reads_the_same_altitude(string name, int from, int to)
    {
        int Feet(string line) => int.Parse(line.Split(' ')[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        Assert.InRange(Feet(Altitude(Hud(name))), from, to);
        Assert.InRange(Feet(Altitude(Isis(name))), from, to);
        if (name == "far_below_zero") Assert.InRange(Feet(Altitude(Pfd(name))), from, to);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(-3, 0)]
    [InlineData(-3, 3)]
    public void At_zero_the_drum_reads_the_same_whichever_way_it_turns(int feet, int other)
    {
        foreach (int altitude in new[] { feet, other })
        {
            // The "000" label and the drum's "00" both stand off the window by the altitude, on their own scales.
            var tape = new[] { new DrawnCell("000", "white", 243, 132.5f - altitude * 0.14f) };
            var drum = new[] { new DrawnCell("00", "green", 259, 132.5f + altitude * 1.3f) };
            Assert.Equal(altitude, A350Pfd.Altitude(tape, drum, 132.5f, 0.14f, 1.3f));
        }
    }

    [Fact]
    public void With_every_adr_failed_the_speed_and_altitude_name_their_source()
    {
        var pfd = Pfd("adrs_failed");
        Assert.Contains("ISIS SPD, white", pfd);
        Assert.Contains("ISIS ALT, white", pfd);
        Assert.DoesNotContain("SPD, white", pfd);
        Assert.Contains("Heading: 039", pfd);
        var hud = Hud("adrs_failed");
        Assert.Contains("ISIS SPD, green", hud);
        Assert.DoesNotContain("SPD, green", hud);
    }

    [Fact]
    public void With_every_ir_failed_the_scale_is_the_gps_track()
    {
        var pfd = Pfd("irs_failed");
        Assert.Contains("GPS track: 039, true", pfd);
        Assert.DoesNotContain(pfd, l => l.StartsWith("Heading", StringComparison.Ordinal) || l.Contains("GPS TRK", StringComparison.Ordinal));
        Assert.Contains("ISIS ATT, white", pfd);
        var nd = A350NdPage.Read(A350Fixtures.OwnOf("v2_nd_irs_failed.json", "ND")!, 3, 4).Select(l => l.Spoken).ToList();
        Assert.Contains("HDG, red", nd);
        Assert.Contains("MAP NOT AVAIL, red", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("Wind", StringComparison.Ordinal));   // its slash alone is drawn
    }

    [Fact]
    public void With_all_navigation_failed_the_flags_and_the_backups_read()
    {
        var pfd = Pfd("sensors_failed");
        foreach (var line in new[] { "V/S, red", "ATT, red", "HDG, red", "BKUP SPD, white", "BKUP ALT, white", "Altitude in meters: -60, green" })
            Assert.Contains(line, pfd);
        Assert.DoesNotContain(pfd, l => l.StartsWith("Heading", StringComparison.Ordinal) || l.StartsWith("Pitch", StringComparison.Ordinal));
    }

    [Fact]
    public void On_the_batteries_the_radio_altimeters_flag_is_named()
    {
        Assert.Contains("Radio altimeter flag: RA, red", Pfd("batteries"));
        Assert.DoesNotContain("RA, red", Pfd("batteries"));
    }

    // Black words on filled boxes, which read as "ATT", "SPD, ALT" and "INIT" with no colour and no seconds.
    [Fact]
    public void The_standby_displays_flags_say_their_boxes_colour()
    {
        Assert.Equal(new[] { "ATT flag, red", "SPD flag, red", "ALT flag, red", "INIT 41 s, red" }, Isis("aligning"));
        var failed = Isis("irs_failed");
        Assert.Equal("HDG flag, amber", failed[0]);
        Assert.Contains("Altitude: 36 feet", failed);
        Assert.DoesNotContain(failed, l => l.StartsWith("Heading", StringComparison.Ordinal));
        Assert.DoesNotContain(Isis("below_zero"), l => l.Contains("flag", StringComparison.Ordinal));
    }

    // The navigation picture counts down too after an ISIS failure ends (OTHH, 2026-12-26): it read "INIT s, red".
    [Fact]
    public void The_standby_navigation_displays_countdown_says_its_seconds()
    {
        var snd = A350GroundDisplays.ReadSnd(A350Fixtures.Capture("v2_snd_initializing.json"));
        Assert.Contains("INIT 66 s, red", snd);
        Assert.Single(snd, l => l.Contains("INIT", StringComparison.Ordinal));
    }

    // The navigation picture draws the same flag before the IRs align (OTHH, 2026-12-26): it read "HDG, black", last.
    [Fact]
    public void The_standby_navigation_displays_heading_flag_says_its_boxes_colour()
    {
        var snd = A350GroundDisplays.ReadSnd(A350Fixtures.Capture("v2_snd_aligning.json"));
        Assert.Equal("HDG flag, amber", snd[0]);
        Assert.Contains("Ground speed: 0, green", snd);
        Assert.DoesNotContain(snd, l => l.Contains("black", StringComparison.Ordinal));
    }
}
