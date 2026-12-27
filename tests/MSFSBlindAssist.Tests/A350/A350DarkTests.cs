using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Plan v2-01 Task 9: whether a display is dark comes from its draw, never from a power variable (measured in Task 5: a unit that is
// off, starting or failed starts no display, and the 2.0.0 keeps no power variable a screen follows). A screen is dark when its latest
// reading says so; a gauge that is no display unit when its latest draw drew nothing; with nothing read yet the read that follows decides.
public class A350DarkTests
{
    internal static A350DisplayPanel Panel(string name) => IniBuildsA350Definition.DisplayPanels.Single(d => d.Panel == name);

    /// <summary>An empty draw of <paramref name="gauge"/>: a display that drew nothing.</summary>
    internal static A350DrawCapture Nothing(string gauge) =>
        new(gauge, Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1) { Shapes = Array.Empty<DrawnShape>() };

    /// <summary>The captain's lit PFD and ND on the ground, each its own 2.0.0 capture, at home.</summary>
    internal static A350ScreenReading? CaptainSide(A350Screen screen) => screen switch
    {
        A350Screen.CaptainPfd => A350PfdMonitorTests.Lit(screen, A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground")),
        A350Screen.CaptainNd => A350PfdMonitorTests.Lit(screen, A350PfdMonitorTests.Nd("v2_nd_cpt_arc_20")),
        _ => null,
    };

    /// <summary>The center upper unit's draw as the bridge hands it to the E/WD monitor (<see cref="A350Ewd.Pair"/> of its two screens'
    /// own readings), from one of the 1.2.8 CTR captures still waiting for their 2.0.0 capture (A350NoOldVersionTests.Waiting: the
    /// reversers): the engine and warning display its left half, the system display its right half.</summary>
    internal static A350DrawCapture OldCtrUnit(A350DrawCapture old) =>
        A350Ewd.Pair(new A350ScreenReading?[]
        {
            A350PfdMonitorTests.Lit(A350Screen.EngineWarning, CutInTwo(old, 0)),
            A350PfdMonitorTests.Lit(A350Screen.SystemDisplay, CutInTwo(old, 1)),
        })!;

    /// <summary>One half of a two-display capture (0 left, 1 right) in that display's own coordinates: each record to the left of x 836
    /// (where a 1.2.8 gauge's right display began; a text, frame or element by where it lands, a shape by its left edge) is the left
    /// display's, every other the right one's, cut by the unit splitter itself. Also how A350PfdTests cut a unit capture a test has
    /// added untagged texts to.</summary>
    internal static A350DrawCapture CutInTwo(A350DrawCapture gauge, int half)
    {
        const float RightDisplayAt = 836f;
        const int Left = 1, Right = 2;
        int Of(float x) => x < RightDisplayAt ? Left : Right;
        var tagged = gauge with
        {
            Texts = (gauge.Texts ?? Array.Empty<DrawnText>()).Select(t => t with { Display = Of(t.X) }).ToList(),
            Frames = (gauge.Frames ?? Array.Empty<DrawnFrame>()).Select(f => f with { Display = Of(f.X) }).ToList(),
            Elements = (gauge.Elements ?? Array.Empty<DrawnElement>()).Select(e => e with { Display = Of(e.X) }).ToList(),
            Shapes = gauge.Shapes?.Select(s => s with { Display = Of(s.X0) }).ToList(),
            Displays = new[] { new DrawnDisplay(Left, "left", 0, 0, 1), new DrawnDisplay(Right, "right", RightDisplayAt, 0, 1) },
        };
        return A350UnitSplit.Split(tagged)[half].Own;
    }

    /// <summary>The center upper unit's draw as the bridge hands it to the E/WD monitor (<see cref="A350Ewd.Pair"/>), from a 2.0.0 unit
    /// capture <paramref name="v2File"/>: each screen its own display's capture, either dark.</summary>
    internal static A350DrawCapture UnitOf(string v2File, bool engineDark = false, bool warningDark = false) =>
        A350Ewd.Pair(new A350ScreenReading?[]
        {
            engineDark ? A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning)
                : A350PfdMonitorTests.Lit(A350Screen.EngineWarning, A350Fixtures.OwnOf(v2File, A350Ewd.EngineWarningClass)!),
            warningDark ? A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay)
                : A350PfdMonitorTests.Lit(A350Screen.SystemDisplay, A350Fixtures.OwnOf(v2File, A350Ewd.SystemDisplayClass)!),
        })!;

    /// <summary>The center upper unit with both its displays dark, as the bridge hands it (no 2.0.0 capture of a dark unit through
    /// the app yet: built from two dark readings, as the service gives them for a unit that is off).</summary>
    internal static A350DrawCapture DarkUnit() => A350Ewd.Pair(new[]
    {
        A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay),
    })!;

    /// <summary>A definition whose display monitor has read these screens and drawn these gauges for eight ticks (every quiet gauge).</summary>
    internal static async Task<IniBuildsA350Definition> Fed(Func<A350Screen, A350ScreenReading?> screens, Func<string, int, A350DrawCapture?> gauges,
        IniBuildsA350Definition? def = null)
    {
        def ??= new IniBuildsA350Definition();
        def.Pfd = A350PfdMonitorTests.New(A350PfdMonitorTests.Screens(screens), A350PfdMonitorTests.Each(gauges), _ => false, _ => { });
        for (int t = 0; t < 8; t++) await def.Pfd.TickAsync();
        return def;
    }

    private static string Text(IniBuildsA350Definition def, string panel)
    {
        Assert.True(def.TryGetDisplayOverride(Panel(panel).Key, 1, out var text));
        return text;
    }

    [Fact]
    public async Task A_display_with_nothing_read_yet_is_not_called_dark()
    {
        var none = new IniBuildsA350Definition();   // no reader running
        var unread = await Fed(_ => null, (_, _) => null);   // a reader that has read nothing good yet
        foreach (var def in new[] { none, unread })
            foreach (var d in IniBuildsA350Definition.DisplayPanels)
            {
                Assert.False(def.IsDark(d));
                Assert.False(def.IsScreenDark(d.Panel));
                Assert.Equal(d.Panel + "\r\n" + IniBuildsA350Definition.NotAvailableYet, Text(def, d.Panel));
            }
    }

    [Fact]
    public async Task A_dark_reading_is_dark()
    {
        var def = await Fed(s => s == A350Screen.CaptainPfd ? A350PfdMonitorTests.DarkReading(s) : CaptainSide(s), (_, _) => null);
        Assert.True(def.IsDark(Panel("Captain PFD")));
        Assert.True(def.IsScreenDark("Captain PFD"));
        Assert.Equal("Captain PFD\r\n" + IniBuildsA350Definition.DarkScreen, Text(def, "Captain PFD"));
        // Its neighbour on the same unit reads on.
        Assert.False(def.IsDark(Panel("Captain ND")));
        Assert.Contains("Ground speed: 0, green", Text(def, "Captain ND"));
    }

    [Fact]
    public async Task A_gauge_that_drew_nothing_is_dark()
    {
        var fcu = Nothing("FCU");
        var def = await Fed(_ => null, (g, i) => g switch
        {
            "FCU" => fcu,
            "RMP" when i == 0 => A350Fixtures.Capture("v2_rmp1_vhf.json"),
            "BAT" => Nothing("BAT"),
            _ => null,
        });
        Assert.True(def.IsDark(Panel("FCU display")));
        Assert.Equal("FCU display\r\n" + IniBuildsA350Definition.DarkScreen, Text(def, "FCU display"));
        Assert.False(def.IsDark(Panel("RMP 1 display")));
        Assert.Contains("VHF1: active 122.800, white; standby 123.450, cyan; selected to transmit, green", Text(def, "RMP 1 display"));
        // The BAT display keeps its own wording for a blank screen.
        Assert.False(def.IsDark(Panel("BAT display")));
        Assert.Equal("BAT display\r\nBattery voltage display: blank", Text(def, "BAT display"));
    }

    [Fact]
    public void The_display_table_names_no_power_variable()
    {
        var type = typeof(A350DisplayPanel);
        Assert.DoesNotContain(type.GetProperties(), p => p.Name.Contains("Power", StringComparison.OrdinalIgnoreCase));
        foreach (var d in IniBuildsA350Definition.DisplayPanels)
        {
            // A display reads its screens or its gauge, never both and never neither.
            bool screens = type.GetProperty("Screens")?.GetValue(d) is A350Screen[] { Length: > 0 };
            Assert.True(screens ^ type.GetProperty("Gauge")?.GetValue(d) is string, d.Panel);
            foreach (var p in type.GetProperties().Where(p => p.PropertyType == typeof(string)))
                Assert.DoesNotMatch("^(L:)?INI_|_POWERED$", (string?)p.GetValue(d) ?? "");
        }
    }

    [Fact]
    public async Task A_moved_displays_text_starts_with_its_screen()
    {
        var pfd = CaptainSide(A350Screen.CaptainPfd)!;
        var moved = pfd with
        {
            Shown = pfd.Shown! with { Unit = A350Unit.OuterLeft, Half = A350Half.Right },
            Said = A350UnitTables.Elsewhere(A350Screen.CaptainPfd, A350Unit.OuterLeft),
        };
        var def = await Fed(s => s == A350Screen.CaptainPfd ? moved : CaptainSide(s), (_, _) => null);
        var text = Text(def, "Captain PFD");
        Assert.StartsWith("Captain PFD\r\nOn the captain's outer screen.\r\n", text);
        Assert.Contains("FMA engagement: 1 FD 2, white", text);

        // Moved and dark: where it is, then dark.
        var movedDark = moved with { Shown = moved.Shown! with { Capture = Nothing("DU_A350") }, Dark = true };
        var dark = await Fed(s => s == A350Screen.CaptainPfd ? movedDark : CaptainSide(s), (_, _) => null);
        Assert.Equal("Captain PFD\r\nOn the captain's outer screen.\r\n" + IniBuildsA350Definition.DarkScreen, Text(dark, "Captain PFD"));
    }
}
