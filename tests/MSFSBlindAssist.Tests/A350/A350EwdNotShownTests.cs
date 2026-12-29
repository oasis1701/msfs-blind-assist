using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Review 2, Important 2: a center upper display that is starting or shown on no screen was said to be off with no power. The paired
/// draw (<see cref="A350Ewd.Pair"/>) leaves out a dark screen and a screen with nothing shown alike, so the ECAM panel's SD page status
/// display said "The SD is off: no power." and the E/WD window's section "Dark: its screen is off or has no power." under a first line
/// saying the display was starting: two causes for one display. A starting or not-shown screen is said in the reading's own words
/// (<see cref="IniBuildsA350Definition.NoDisplayWords"/>, as every other status display says it); "dark" stays for a dark screen.
/// </summary>
public class A350EwdNotShownTests
{
    private const string File = "v2_ewd_gen1a_procedure.json";
    private const string SelfTest = "SELF TEST IN PROGRESS";
    private const double ElecDc = 3;

    private static A350ScreenReading Lit(A350Screen screen) =>
        A350PfdMonitorTests.Lit(screen, A350Fixtures.OwnOf(File, screen == A350Screen.EngineWarning ? A350Ewd.EngineWarningClass : A350Ewd.SystemDisplayClass)!);

    private static A350ScreenReading Starting(A350Screen screen) => new(screen, null, A350UnitState.Starting, false, SelfTest);

    private static A350ScreenReading NotShown(A350Screen screen) => new(screen, null, A350UnitState.On, false, A350ScreenReading.NotShown);

    /// <summary>A definition whose display monitor and E/WD monitor read <paramref name="ewd"/> and <paramref name="sd"/>, the SD page
    /// variable at ELEC DC.</summary>
    private static async Task<IniBuildsA350Definition> Reading(A350ScreenReading ewd, A350ScreenReading sd)
    {
        var values = new Dictionary<string, double>(StringComparer.Ordinal) { [IniBuildsA350Definition.SdPageKey] = ElecDc };
        var def = new IniBuildsA350Definition { Cached = (_, key) => values.TryGetValue(key, out var v) ? v : null };
        def.Attach(new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero));
        await A350DarkTests.Fed(s => s == A350Screen.EngineWarning ? ewd : s == A350Screen.SystemDisplay ? sd : null, (_, _) => null, def);
        def.Ecam = new A350EcamMonitor(_ => false, _ => { });
        def.Ecam.Observe(A350Ewd.Pair(new[] { ewd, sd }));
        Assert.NotNull(def.Ecam.LatestCapture);
        return def;
    }

    private static string SdStatus(IniBuildsA350Definition def)
    {
        Assert.True(def.TryGetDisplayOverride(IniBuildsA350Definition.SdPageKey, ElecDc, out var text));
        return text;
    }

    private static string Head => A350SdText.PageName(ElecDc) + " page\r\n";

    [Fact]
    public async Task The_sd_status_display_says_starting_not_shown_and_dark_apart()
    {
        var sd = Lit(A350Screen.SystemDisplay);
        var starting = SdStatus(await Reading(Starting(A350Screen.EngineWarning), sd));
        var notShown = SdStatus(await Reading(NotShown(A350Screen.EngineWarning), sd));
        var dark = SdStatus(await Reading(A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), sd));
        Assert.Equal(Head + SelfTest, starting);
        Assert.Equal(Head + A350ScreenReading.NotShown, notShown);
        Assert.Equal(Head + IniBuildsA350Definition.DarkScreen, dark);
    }

    private sealed class NoRows : IA350WindowRows
    {
        public string? State(string row) => null;
        public void Press(string row, double value = 1) { }
        public void Toggle(string row) { }
        public void Type(string row, string text) { }
    }

    private static List<string> EwdWindow(IniBuildsA350Definition def)
    {
        using var window = new A350EwdWindow(def.EwdFeed(), new NoRows());
        window.StartLive();
        return window.Controls.OfType<DisplayListBox>().Single().Items.Cast<string>().ToList();
    }

    /// <summary>The lines of the window's section <paramref name="title"/> ("Engine display:"), up to the next section.</summary>
    private static List<string> Section(List<string> rows, string title)
    {
        int at = rows.IndexOf(title);
        Assert.True(at >= 0, title + " missing: " + string.Join(" | ", rows));
        return rows.Skip(at + 1).TakeWhile(r => r is not ("Engine display:" or "Mailbox:" or "Warning display:")).ToList();
    }

    [Theory]
    [InlineData(A350Screen.EngineWarning, "Engine display:")]
    [InlineData(A350Screen.SystemDisplay, "Warning display:")]
    public async Task The_ewd_window_says_one_cause_for_a_display_in_its_section(A350Screen screen, string section)
    {
        A350ScreenReading Other(A350Screen s) => Lit(s == A350Screen.EngineWarning ? A350Screen.SystemDisplay : A350Screen.EngineWarning);
        var other = Other(screen);
        async Task<List<string>> With(A350ScreenReading reading) => EwdWindow(screen == A350Screen.EngineWarning
            ? await Reading(reading, other) : await Reading(other, reading));

        var starting = await With(Starting(screen));
        Assert.Equal(new[] { SelfTest }, Section(starting, section));
        Assert.Single(starting, SelfTest);   // never once in the first line and again in the section
        Assert.DoesNotContain(IniBuildsA350Definition.DarkScreen, starting);

        var notShown = await With(NotShown(screen));
        Assert.Equal(new[] { A350ScreenReading.NotShown }, Section(notShown, section));
        Assert.Single(notShown, A350ScreenReading.NotShown);
        Assert.DoesNotContain(IniBuildsA350Definition.DarkScreen, notShown);

        var dark = await With(A350PfdMonitorTests.DarkReading(screen));
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, Section(dark, section));
        Assert.DoesNotContain(A350ScreenReading.NotShown, dark);
        Assert.DoesNotContain(SelfTest, dark);

        // Three different sentences for the one display.
        Assert.Equal(3, new[] { Section(starting, section)[0], Section(notShown, section)[0], Section(dark, section)[0] }.Distinct().Count());
    }
}
