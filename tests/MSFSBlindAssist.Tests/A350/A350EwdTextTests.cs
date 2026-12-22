using System.Text.Json;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The Alt+E window's text: the upper display (E/WD) as the pilot sees it, the engine block and the warning display, every
// line with its colours, the ECAM cursor and action box said where they are. On 2.0.0 (plan v2-05 Task 3) it reads the center upper
// unit's two displays, each in its own coordinates.
public class A350EwdTextTests
{
    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture(name + ".json");

    [Fact]
    public void The_window_reads_the_warning_display_with_cursor_and_box()
    {
        var lines = A350EwdText.Build(Fixture("v2_ewd_alerts_3")).Split('\n');
        int wd = Array.IndexOf(lines, "Warning display:");
        Assert.True(wd >= 0);
        Assert.Equal("CONFIG SPEED BRAKES NOT RETRACTED, red", lines[wd + 1]);
        Assert.Equal("CLEAR, cyan (selected, to do)", lines[wd + 2]);
        Assert.Contains("Engine display:", lines);
        Assert.True(Array.IndexOf(lines, "Engine display:") < wd);
    }

    // A tester, 2026-11-16: "The engine display still seems to have the lower display stuff inside of it". The system page and the permanent
    // data line are the SD window's (Alt+S): Alt+E reads the engine display and the warning display alone. On 2.0.0 the page and the
    // permanent data are drawn by the left display under the engine display.
    [Theory]
    [InlineData("v2_sd_fuel_apu", "FUEL")]
    [InlineData("v2_sd_status_gen1a", "STATUS")]
    [InlineData("v2_sd_wheel_engines", "WHEEL")]
    public void The_window_reads_the_upper_display_alone(string fixture, string title)
    {
        var capture = Fixture(fixture);
        Assert.Contains(A350Ewd.Read(capture).SystemDisplay, r => r.Any(c => c.Text == title));   // the page is drawn
        var lines = A350EwdText.Build(capture).Split('\n');
        Assert.DoesNotContain(lines, l => l.StartsWith(title + ",", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("System display", StringComparison.Ordinal) || l == "Permanent data:"
            || l.StartsWith("TAT", StringComparison.Ordinal) || l.StartsWith("Fuel on board", StringComparison.Ordinal));
        Assert.Equal("Warning display:", lines.Last(l => l.EndsWith(" display:", StringComparison.Ordinal)));
    }

    // Review 2026-11-04 (display R1): the STATUS key with nothing for STATUS shows another page under its number; it was
    // said "Status page" over the CRUISE page's values, read as STATUS fields. The SD window names the page shown.
    [Theory]
    // Plan v2-05 Task 4: 2.0.0's case is A350SdPagesLiveTests.A_status_key_showing_another_page_reads_that_page.
    [InlineData("v2_sd_status_air", "Status page, showing the Cruise page", "Cabin altitude: 6800 FT, green")]
    [InlineData("v2_sd_status_wheel_park_brk", "Status page, showing the Wheel page", "Brake 1 temperature: 535 °C, amber", Skip = "needs a 2.0.0 capture: STATUS over the WHEEL page with BRAKES PARK BRK ON")]
    public void A_status_key_showing_another_page_is_read_as_that_page(string fixture, string title, string line)
    {
        var lines = A350SdText.Build(Fixture(fixture), 14).Split("\r\n");
        Assert.Equal(title, lines[0]);
        Assert.Contains(line, lines);
    }

    [Fact]
    public void No_messages_and_no_power_are_said()
    {
        var unit = Fixture("v2_ewd_apu_memos");
        var sd = unit.Displays!.Single(d => d.Class == "SD").Ptr;
        var quiet = unit with { Texts = unit.Texts.Where(t => t.Display != sd).ToList() };   // the warning display shows nothing
        var lines = A350EwdText.Build(quiet).Split('\n');
        Assert.Equal("No messages", lines[Array.IndexOf(lines, "Warning display:") + 1]);
        var dark = new A350DrawCapture("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)
        {
            Displays = Array.Empty<DrawnDisplay>(),
        };
        Assert.Equal("Dark: its screen is off or has no power.", A350EwdText.Build(dark));   // the one dark sentence (fix wave item 10)
        Assert.Equal("The A350 displays are not available yet.", A350EwdText.Build(null));
    }

    // The window reads the two screens' own readings (A350Ewd.Pair), as a capture of the whole unit reads: each screen's records keep
    // their display, in its own coordinates. A dark or failed screen is as the 1.2.8 bridge had it: dark reads the dark line in its own
    // section (the other reads on), failed reads nothing (null: a missing warning display would read as no messages).
    [Fact]
    public void The_two_screens_read_as_the_unit_reads()
    {
        const string file = "v2_ewd_gen1a_procedure.json";
        var ewd = A350PfdMonitorTests.Lit(A350Screen.EngineWarning, A350Fixtures.OwnOf(file, "EWD")!);
        var sd = A350PfdMonitorTests.Lit(A350Screen.SystemDisplay, A350Fixtures.OwnOf(file, "SD")!);
        string unit = A350EwdText.Build(A350Fixtures.Capture(file));
        Assert.Equal(unit, A350EwdText.Build(A350Ewd.Pair(new[] { ewd, sd })));
        Assert.Equal(unit, A350EwdText.Build(A350Ewd.Pair(new[] { sd, ewd })));

        var engineDark = A350EwdText.Build(A350Ewd.Pair(new[] { A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), sd })).Split('\n');
        Assert.Equal(new[] { "Engine display:", IniBuildsA350Definition.DarkScreen }, engineDark.Take(2));
        Assert.Equal(unit.Split('\n').SkipWhile(l => l != "Warning display:"), engineDark.Skip(2));
        var warningDark = A350EwdText.Build(A350Ewd.Pair(new[] { ewd, A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay) })).Split('\n');
        Assert.Equal(new[] { "Warning display:", IniBuildsA350Definition.DarkScreen }, warningDark.SkipWhile(l => l != "Warning display:"));
        Assert.Equal(unit.Split('\n').TakeWhile(l => l != "Warning display:"), warningDark.TakeWhile(l => l != "Warning display:"));
        Assert.Equal(IniBuildsA350Definition.DarkScreen, A350EwdText.Build(A350Ewd.Pair(new[]
        {
            A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay),
        })));
        Assert.Null(A350Ewd.Pair(new[] { ewd, A350PfdMonitorTests.Failed(A350Screen.SystemDisplay) }));
        Assert.Null(A350Ewd.Pair(new[] { ewd }));
    }
}
