using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-03 Task 2: on the A350 2.0.0 each MFD is a display of the center lower unit, read from its own capture in its own
/// coordinates (the unit split, <see cref="A350MfdFixtures"/>). No reader shifts the first officer's side by the 1.2.8 gauge's 836, the
/// status display and the windows read a refitted screen from its own reading, and a switched-off unit reads dark.
/// </summary>
public class A350MfdOwnScreenTests
{
    /// <summary>An MFD's width in its own coordinates.</summary>
    internal const float MfdWidth = 836f;

    // v2_mfd_active_fpln: both MFDs on ACTIVE/F-PLN of one flight plan. Each side read from its own capture gives the same lines at
    // the same click points; only the system menu (FMS 1, FMS 2) and each FMS's own scratchpad message differ, as the capture shows.
    [Fact]
    public void No_reader_shifts_the_first_officers_side()
    {
        var captain = A350MfdFixtures.Lines("v2_mfd_active_fpln", 0);
        var firstOfficer = A350MfdFixtures.Lines("v2_mfd_active_fpln", 1);
        Assert.Equal("ACTIVE/F-PLN", Assert.Single(captain, l => l.Kind == "title").Spoken);
        Assert.Equal(captain.Count, firstOfficer.Count);
        Assert.Equal(captain.Select(l => (l.Kind, l.ClickX, l.ClickY)), firstOfficer.Select(l => (l.Kind, l.ClickX, l.ClickY)));
        var differ = captain.Zip(firstOfficer).Where(p => p.First.Spoken != p.Second.Spoken)
            .Select(p => (p.First.Spoken, p.Second.Spoken)).ToList();
        Assert.Equal(new[]
        {
            ("FMS 1 menu, cyan", "FMS 2 menu, cyan"),
            ("Scratchpad: NAV ACCURACY UPGRADED, white", "Scratchpad: DEST EFOB BELOW MIN, amber"),
        }, differ);
        Assert.All(firstOfficer, l => Assert.InRange(l.ClickX, 0, MfdWidth));   // its own coordinates
    }

    // A line whose words are a value and nothing that names it (the plan's rule: no page ships a value without its label): a number,
    // a number with a slash or a colon ("1/8", "00:00"), each followed only by lowercase words, the role, state and color words the
    // reader adds ("10 menu, grey", "10, combo box, collapsed, dimmed"). The cockpit's own words are capitals, so a unit ("1013 HPA")
    // or a label passes.
    private static readonly Regex BareNumber = new(@"^[-+]?\d+([.,:/]\d+)*( [a-z][a-z ]*)?(, [a-z][a-z ]*)*$", RegexOptions.Compiled);

    public static IEnumerable<object[]> Sides() =>
        A350MfdFixtures.All().SelectMany(f => new[] { 0, 1 }.Select(side => new object[] { f, side }));

    [Theory]
    [MemberData(nameof(Sides))]
    public void Every_v2_mfd_fixture_reads_without_a_bare_number(string fixture, int side)
    {
        var reading = A350MfdFixtures.Reading(fixture, side);
        if (reading.Shown is null)
        {
            Assert.Equal("v2_mfd_dark", fixture);   // the one capture with no MFD drawn: A_dark_mfd_reads_dark
            return;
        }
        var lines = A350MfdShapes.ReadCapture(reading.Shown.Capture);
        Assert.NotEmpty(lines);
        Assert.DoesNotContain(lines, l => BareNumber.IsMatch(l.Spoken));
        Assert.DoesNotContain(lines.Select(A350MfdWording.Speak), s => BareNumber.IsMatch(s));
        Assert.DoesNotContain(lines.Select(A350MfdPage.Shown), s => BareNumber.IsMatch(s));   // the window's rows
    }

    // The rule's own cases: a value with nothing naming it fails, a value with its label or unit passes.
    [Theory]
    [InlineData("10 menu, grey", true)]
    [InlineData("10, combo box, collapsed, dimmed", true)]
    [InlineData("1/8, white", true)]
    [InlineData("1/6", true)]
    [InlineData("00:00, green", true)]
    [InlineData("-2.5, green", true)]
    [InlineData("250", true)]
    [InlineData("MODE AND RANGE: 10 menu, grey", false)]
    [InlineData("PILOT STORED RTEs: 1/8, white", false)]
    [InlineData("EFIS CP BACKUP: 1013 HPA, grey", false)]
    [InlineData("1013 HPA", false)]
    public void A_bare_number_is_a_value_with_nothing_naming_it(string line, bool bare) => Assert.Equal(bare, BareNumber.IsMatch(line));

    // v2_mfd_dark: the center lower unit switched off draws no display; both MFDs read dark, on the status display and in the window.
    [Fact]
    public async Task A_dark_mfd_reads_dark()
    {
        Assert.Empty(A350UnitSplit.Split(A350Fixtures.Capture("v2_mfd_dark.json")));
        foreach (int side in new[] { 0, 1 })
        {
            var reading = A350MfdFixtures.Reading("v2_mfd_dark", side);
            Assert.True(reading.Dark);
            Assert.Null(reading.Shown);
            var panel = IniBuildsA350Definition.MfdPanel(side);
            var def = await A350DarkTests.Fed(s => s == panel.Screens[0] ? reading : null, (_, _) => null);
            Assert.True(def.IsScreenDark(panel.Panel));
            Assert.True(def.TryGetDisplayOverride(panel.Key, 1, out var text));
            Assert.Equal(panel.Panel + "\r\nDark: its screen is off or has no power.", text);
            var (lines, listed, shown) = A350MfdWindow.PageLines(def.PanelCapture(panel), dark: def.IsScreenDark(panel.Panel));
            Assert.Empty(lines);
            Assert.Empty(listed);
            Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, shown);
        }
    }

    // Plan v2-03 C4, for any refitted screen (plans 04 and 05 add theirs): its status display row and its window read the screen's
    // own reading's capture, never a 1.2.8 gauge composed from it.
    [Fact]
    public async Task A_refitted_screen_reads_its_own_readings_capture()
    {
        var ownCapture = IniBuildsA350Definition.DisplayPanels.Where(d => d.OwnCapture).ToList();
        Assert.Subset(ownCapture.Select(d => d.Screens[0]).ToHashSet(), new HashSet<A350Screen> { A350Screen.CaptainMfd, A350Screen.FirstOfficerMfd });
        foreach (var d in IniBuildsA350Definition.DisplayPanels)
        {
            if (d.OwnCapture)
            {
                Assert.Null(d.Gauge);
                Assert.Throws<InvalidOperationException>(() => d.ReadsGauge);
            }
            else _ = d.ReadsGauge;   // a gauge's own draw
        }

        foreach (int side in new[] { 0, 1 })
        {
            var panel = IniBuildsA350Definition.MfdPanel(side);
            var reading = A350MfdFixtures.Reading("v2_mfd_active_fpln", side);
            var def = await A350DarkTests.Fed(s => s == panel.Screens[0] ? reading : null, (_, _) => null);
            Assert.Same(reading.Shown!.Capture, def.PanelCapture(panel));
            Assert.Same(reading.Shown.Capture, def.PanelCapture(panel, sincePress: true));
            Assert.True(def.TryGetDisplayOverride(panel.Key, 1, out var text));
            Assert.Equal(new[] { panel.Panel }.Concat(panel.Read(reading.Shown.Capture)), text.Split("\r\n"));
            Assert.Contains("ACTIVE/F-PLN", text);
        }
    }

    /// <summary>The MFD window wired to a definition as the Shift+M key wires it (IniBuildsA350Definition.ShowMfdWindow): each side's
    /// own capture, its darkness and its reading's words. Built before any await: a window made after one hangs the test.</summary>
    private static A350MfdWindow WindowOf(IniBuildsA350Definition def)
    {
        var input = new A350MfdInput(_ => { }, (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(true));
        return new A350MfdWindow(side => def.PanelCapture(IniBuildsA350Definition.MfdPanel(side)),
            side => def.FreshPanelCaptureAsync(IniBuildsA350Definition.MfdPanel(side)),
            side => def.IsDark(IniBuildsA350Definition.MfdPanel(side)), input, new SpeechCapture(),
            noDisplay: side => def.PanelNoDisplayWords(IniBuildsA350Definition.MfdPanel(side)))
        { Wait = _ => Task.CompletedTask };
    }

    private static Task ReadAsync(A350MfdWindow window, int side)
    {
        var box = (System.Windows.Forms.ComboBox)typeof(A350MfdWindow).GetField("_side", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(window)!;
        box.SelectedIndex = side;
        return (Task)typeof(A350MfdWindow).GetMethod("RefreshAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, new object[] { false })!;
    }

    private static List<string> Rows(A350MfdWindow window) => window.DisplayList.Items.Cast<object>().Select(o => o.ToString()!).ToList();

    /// <summary>The window's page and the status display for a side whose reading shows no display: both say the reading's words.</summary>
    private static async Task AssertSaysTheReadingsWords(int side, A350ScreenReading reading)
    {
        var def = new IniBuildsA350Definition();
        using var window = WindowOf(def);
        var panel = IniBuildsA350Definition.MfdPanel(side);
        await A350DarkTests.Fed(s => s == panel.Screens[0] ? reading : null, (_, _) => null, def);
        Assert.True(def.TryGetDisplayOverride(panel.Key, 1, out var text));
        var status = text.Split("\r\n");
        Assert.Equal(new[] { panel.Panel, reading.Said }, status);
        await ReadAsync(window, side);
        Assert.Equal(status.Skip(1), Rows(window));
        Assert.DoesNotContain(A350MfdWindow.NoPower, Rows(window));
    }

    // A side's MFD on no unit (its unit hosts another display, and no other unit shows it): "Not shown on any screen.", as the status
    // display says it, never the dark sentence while the unit has power.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public Task An_mfd_shown_on_no_screen_says_so(int side) => AssertSaysTheReadingsWords(side,
        new A350ScreenReading(IniBuildsA350Definition.MfdPanel(side).Screens[0], null, A350UnitState.On, false, A350ScreenReading.NotShown));

    // A side's MFD while its unit starts: the unit's own self-test words (v2_unit_inner_left_starting's), as the status display says them.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public Task An_mfd_on_a_starting_unit_says_so(int side) => AssertSaysTheReadingsWords(side,
        new A350ScreenReading(IniBuildsA350Definition.MfdPanel(side).Screens[0], null, A350UnitState.Starting, false,
            "SAFETY TEST IN PROGRESS (MAX 30 SECONDS)"));

    // The window on the first officer's side reads the first officer's own MFD: its FMS 2 menu and its own scratchpad message, never the
    // captain's.
    [Fact]
    public async Task The_first_officers_side_reads_the_first_officers_mfd()
    {
        var def = new IniBuildsA350Definition();
        using var window = WindowOf(def);
        var captain = A350MfdFixtures.Reading("v2_mfd_active_fpln", 0);
        var firstOfficer = A350MfdFixtures.Reading("v2_mfd_active_fpln", 1);
        await A350DarkTests.Fed(s => s == A350Screen.CaptainMfd ? captain : s == A350Screen.FirstOfficerMfd ? firstOfficer : null,
            (_, _) => null, def);
        await ReadAsync(window, 1);
        var rows = Rows(window);
        Assert.Contains(rows, r => r.StartsWith("FMS 2", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Contains("DEST EFOB BELOW MIN", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, r => r.Contains("NAV ACCURACY UPGRADED", StringComparison.Ordinal) || r.StartsWith("FMS 1", StringComparison.Ordinal));
        await ReadAsync(window, 0);
        Assert.Contains(Rows(window), r => r.Contains("NAV ACCURACY UPGRADED", StringComparison.Ordinal));
    }

    // What a reading gives a refitted screen's reader: its own capture; a dark screen an empty one (nothing drawn); none for a reading
    // that failed or was never made.
    [Fact]
    public void A_reading_gives_its_own_capture_an_empty_one_dark_and_none_failed()
    {
        var lit = A350MfdFixtures.Reading("v2_mfd_active_fpln");
        Assert.Same(lit.Shown!.Capture, IniBuildsA350Definition.ReadingCapture(lit));
        var dark = IniBuildsA350Definition.ReadingCapture(A350MfdFixtures.Reading("v2_mfd_dark"));
        Assert.NotNull(dark);
        Assert.True(dark!.Ok);
        Assert.True(A350UnitSplit.DrewNothing(dark));
        // One empty capture per reading: the same object each time the window asks for the same latest reading (it tells draws apart
        // by identity), a new one with the next reading.
        var darkReading = A350MfdFixtures.Reading("v2_mfd_dark");
        Assert.Same(IniBuildsA350Definition.ReadingCapture(darkReading), IniBuildsA350Definition.ReadingCapture(darkReading));
        Assert.NotSame(IniBuildsA350Definition.ReadingCapture(darkReading), IniBuildsA350Definition.ReadingCapture(darkReading with { }));
        Assert.Null(IniBuildsA350Definition.ReadingCapture(null));
        Assert.Null(IniBuildsA350Definition.ReadingCapture(
            new A350ScreenReading(A350Screen.CaptainMfd, null, A350UnitState.Unknown, false, A350ScreenReading.Unreadable)));
    }
}
