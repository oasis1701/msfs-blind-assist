using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Plan 28, task 15: Ctrl+W and Ctrl+0 speak without color words (an amber or red part still says so); the windows keep their lines.
public class A350HotkeyWordingTests
{
    [Fact]
    public void Ctrl_w_says_the_four_items_without_colors() =>
        Assert.Equal("53N030W, 102 degrees, 283 nautical miles, 14:47",
            A350Hotkeys.ToWaypoint("To waypoint: 53N030W, white; track 102°, green; 283 NM, green; ETA 14:47, green"));

    [Fact]
    public void A_part_the_nd_does_not_draw_is_left_out() =>
        Assert.Equal("RIKAL, 80 nautical miles", A350Hotkeys.ToWaypoint("To waypoint: RIKAL, white; 80 NM, green"));

    // Final review M8: with a color kept, the parts are joined by "; " so the color stays with its own part, as R8 did for Ctrl+0.
    [Fact]
    public void An_amber_part_keeps_its_color()
    {
        Assert.Equal("RIKAL; 102 degrees, amber; 80 nautical miles, red",
            A350Hotkeys.ToWaypoint("To waypoint: RIKAL, white; track 102°, amber; 80 NM, red"));
        Assert.Equal("RIKAL; 102 degrees; 80 nautical miles, amber; 14:47",
            A350Hotkeys.ToWaypoint("To waypoint: RIKAL, white; track 102°, green; 80 NM, amber; ETA 14:47, green"));
    }

    // Deferred 22: Plain's own paths, directly.
    [Fact]
    public void Plain_drops_a_color_but_amber_and_red()
    {
        Assert.Equal("LAND3, amber", A350Hotkeys.Plain("LAND3, amber"));
        Assert.Equal("PULL UP, red", A350Hotkeys.Plain("PULL UP, red"));
        Assert.Equal("DUAL", A350Hotkeys.Plain("DUAL, white"));
        Assert.Equal("LS: 110.10, 23 NM", A350Hotkeys.Plain("LS: 110.10, 23 NM, magenta"));
        Assert.Equal("LS: 110.10, 23 NM", A350Hotkeys.Plain("LS: 110.10, 23 NM"));   // no color word: as drawn
        Assert.Equal("PPOS", A350Hotkeys.Plain("PPOS"));
    }

    [Fact]
    public void A_decimal_distance_reads_the_same_on_a_german_pc()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("BI614, 2.6 nautical miles", A350Hotkeys.ToWaypoint("To waypoint: BI614, white; 2.6 NM, green"));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // The owner, 2026-11-25 (F5): the next waypoint call-out gives the distance and the ETA too, in Ctrl+W's words, with no bearing.
    [Fact]
    public void The_next_waypoint_sentence_is_ctrl_ws_words_without_the_track()
    {
        Assert.Equal("Next waypoint 53N030W, 283 nautical miles, 14:47",
            A350Hotkeys.NextWaypoint("To waypoint: 53N030W, white; track 102°, green; 283 NM, green; ETA 14:47, green"));
        Assert.Equal("Next waypoint NOLRU", A350Hotkeys.NextWaypoint("To waypoint: NOLRU, white"));
        Assert.Equal("Next waypoint NOLRU, 12 nautical miles", A350Hotkeys.NextWaypoint("To waypoint: NOLRU, white; track 090°, green; 12 NM, green"));
        Assert.Equal("Next waypoint RIKAL; 80 nautical miles, red; 14:47",
            A350Hotkeys.NextWaypoint("To waypoint: RIKAL, white; track 102°, amber; 80 NM, red; ETA 14:47, green"));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_next_waypoint_distance_reads_the_same_under_a_comma_culture(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("Next waypoint BI614, 6.2 nautical miles, 07:20",
                A350Hotkeys.NextWaypoint("To waypoint: BI614, white; track 296°, green; 6.2 NM, green; ETA 07:20, green"));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Ctrl_0_says_the_capability_without_colors() =>
        Assert.Equal("Approach capability LAND3 DUAL", A350Hotkeys.ApproachCapability("FMA approach: LAND3; DUAL, white"));

    [Fact]
    public void An_amber_capability_keeps_its_color()
    {
        Assert.Equal("Approach capability LAND3, amber; DUAL", A350Hotkeys.ApproachCapability("FMA approach: LAND3, amber; DUAL, white"));
        Assert.Equal("Approach capability LAND3; DUAL, amber", A350Hotkeys.ApproachCapability("FMA approach: LAND3, white; DUAL, amber"));
        Assert.Equal("Approach capability LAND2, amber", A350Hotkeys.ApproachCapability("FMA approach: LAND2, amber"));
        Assert.Equal("Approach capability APPR1 RADIO 50", A350Hotkeys.ApproachCapability("FMA approach: APPR1, white; RADIO, white; 50, cyan"));
    }

    [Fact]
    public void No_waypoint_and_no_capability_read_as_before()
    {
        // The hotkey cases answer these themselves; the helpers leave a colorless or single-part line alone.
        Assert.Equal("PPOS", A350Hotkeys.ToWaypoint("To waypoint: PPOS, white"));
        Assert.Equal("Approach capability", A350Hotkeys.ApproachCapability("FMA approach:"));
    }

    // Plan v2-04 Task 5: the ND read from its own capture on 2.0.0; the TO waypoint's track, distance and ETA need a flight plan.
    [Fact(Skip = "needs a 2.0.0 capture: the climb with a flight plan, the TO waypoint's track, distance and ETA")]
    public void The_nd_windows_line_keeps_its_colors()
    {
        var nd = A350GroundDisplays.ReadNd(A350Fixtures.OwnOf("v2_nd_cpt_climb_to_waypoint.json", "ND")!);
        Assert.Contains("To waypoint: BI614, white; track 296°, green; 6.2 NM, green; ETA 07:20, green", nd);
    }

    [Fact]
    public void The_landing_system_of_the_n_readout_speaks_without_colors() =>
        Assert.Equal("LS: 110.10, 23 NM. LS course: 119",
            A350Hotkeys.LandingSystem(new[] { "LS: 110.10, 23 NM, magenta", "LS course: 119, magenta" }));
}
