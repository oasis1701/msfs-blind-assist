using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The RWY COND / BRAKING ACTION knob's menu, read from the E/WD's draw: nothing else tells what the aircraft holds (no variable
/// gives it). 2.0.0 draws the menu on the engine and warning display (class EWD) in place of the system page: the title, six rows
/// (code, typical description, braking action), the selected row in cyan and the others white.
/// <para>ONE capture of the open menu exists (<c>v2_ewd_rwy_cond_menu_dry.json</c>, the center upper unit on the ground, 2026-12-20,
/// the knob pulled, DRY selected). Every other selection here is DERIVED from it: the cyan color moved to another row's texts
/// (<see cref="Select"/>), which is how the aircraft is taken to draw it, not a capture of it.</para>
/// </summary>
public class A350RunwayConditionMenuTests
{
    internal const string File = "v2_ewd_rwy_cond_menu_dry.json";

    /// <summary>The engine and warning display's own capture of the saved read, as a tick's reading holds it.</summary>
    internal static A350DrawCapture Menu() => A350Fixtures.OwnOf(File, A350Ewd.EngineWarningClass)!;

    /// <summary>Each row's texts as the saved read draws them (code, description lines, braking action lines) and the top of its band;
    /// each band is 58 high (the saved read's cyan frame around DRY: y 562, 59 high).</summary>
    private static readonly Dictionary<int, (int Top, string[] Texts)> Rows = new()
    {
        [6] = (562, new[] { "6", "DRY", "DRY" }),
        [5] = (621, new[] { "5", "WET", "GOOD" }),
        [4] = (680, new[] { "4", "COMPACTED SNOW", "GOOD TO", "MEDIUM" }),
        [3] = (737, new[] { "3", "SNOW", "OR SLIPPERY WHEN WET", "MEDIUM" }),
        [2] = (795, new[] { "2", "STANDING WATER", "OR SLUSH", "MEDIUM TO", "POOR" }),
        [1] = (853, new[] { "1", "ICE", "POOR" }),
    };

    private static bool InRow(DrawnText t, int code) =>
        t.Y >= Rows[code].Top && t.Y < Rows[code].Top + 58 && Rows[code].Texts.Contains(t.Text);

    private static readonly A350Rgba White = new(1, 1, 1, 1);

    /// <summary>DERIVED from the one capture: the saved read with the cyan moved from DRY's row to the rows of
    /// <paramref name="codes"/> (none: no row cyan), the frame around the selected row moved with it.</summary>
    internal static A350DrawCapture Select(params int[] codes)
    {
        var saved = Menu();
        var cyan = saved.Texts.First(t => t.Text == "DRY").Colour;
        Assert.Equal("cyan", A350Rgba.NameOf(cyan));
        var texts = saved.Texts.Select(t =>
            codes.Any(c => InRow(t, c)) ? t with { Colour = cyan }
            : InRow(t, 6) ? t with { Colour = White }
            : t).ToList();
        var frames = saved.Frames.Select(f =>
            f.Wide && Math.Abs(f.Y - Rows[6].Top) < 1 && codes.Length == 1 ? f with { Y = Rows[codes[0]].Top } : f).ToList();
        return saved with { Texts = texts, Frames = frames };
    }

    [Fact]
    public void The_saved_read_is_the_menu_open_on_dry()
    {
        var saved = Menu();
        // What the capture holds: the title, and DRY's three texts cyan while every other row is white.
        Assert.Contains(saved.Texts, t => t.Text == "RWY CONDITION / BRAKING ACTION");
        Assert.Equal(new[] { "6", "DRY", "DRY" }, saved.Texts.Where(t => t.ColourName == "cyan" && t.Y > 550 && t.Y < 920).Select(t => t.Text));
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, 6), A350RunwayConditionMenu.Read(saved));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(5)]
    [InlineData(4)]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(1)]
    public void The_selected_code_is_the_cyan_row(int code) =>
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, code), A350RunwayConditionMenu.Read(Select(code)));

    [Fact]
    public void A_menu_with_no_cyan_row_is_open_and_its_code_not_known() =>
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, null), A350RunwayConditionMenu.Read(Select()));

    [Fact]
    public void A_menu_with_two_cyan_rows_is_not_known() =>
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, null), A350RunwayConditionMenu.Read(Select(5, 2)));

    // A row is read by its description's words; one whose two lines differ in color (a reading across a frame) is no selection.
    [Fact]
    public void A_row_only_half_cyan_is_not_known()
    {
        var three = Select(3);
        var torn = three with { Texts = three.Texts.Select(t => t.Text == "OR SLIPPERY WHEN WET" ? t with { Colour = White } : t).ToList() };
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, null), A350RunwayConditionMenu.Read(torn));
    }

    [Theory]
    [InlineData("ICE")]
    [InlineData("OR SLUSH")]
    [InlineData("COMPACTED SNOW")]
    public void A_menu_missing_one_of_the_six_rows_words_is_not_known(string missing)
    {
        var saved = Menu();
        var partial = saved with { Texts = saved.Texts.Where(t => t.Text != missing).ToList() };
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, null), A350RunwayConditionMenu.Read(partial));
    }

    // A word of the menu drawn above its title belongs to something else: only what stands under the title is a row.
    [Fact]
    public void Only_the_texts_under_the_title_are_rows()
    {
        var saved = Menu();
        var title = saved.Texts.First(t => t.Text == "RWY CONDITION / BRAKING ACTION");
        var stray = saved.Texts.First(t => t.Text == "ICE") with { Y = title.Y - 100, Colour = saved.Texts.First(t => t.Text == "DRY").Colour };
        var withStray = saved with { Texts = saved.Texts.Append(stray).ToList() };
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, 6), A350RunwayConditionMenu.Read(withStray));
    }

    // Every other capture of the unit shows the menu closed: the E/WD with memos, alerts and a procedure, and the WHEEL page itself,
    // which the menu takes the place of.
    [Theory]
    [InlineData("v2_ewd_to_memo.json")]
    [InlineData("v2_ewd_alerts_3.json")]
    [InlineData("v2_ewd_gen1a_procedure.json")]
    [InlineData("v2_ewd_apu_memos.json")]
    [InlineData("v2_sd_wheel_parked.json")]
    [InlineData("v2_sd_wheel_1000_hot.json")]
    public void An_EWD_that_draws_no_menu_is_closed(string file) =>
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Closed, null),
            A350RunwayConditionMenu.Read(A350Fixtures.OwnOf(file, A350Ewd.EngineWarningClass)));

    // The menu is the engine and warning display's (class EWD): the unit's other display, which draws the warnings, holds none.
    [Fact]
    public void The_units_other_display_holds_no_menu() =>
        Assert.Equal(A350RunwayMenuState.Closed,
            A350RunwayConditionMenu.Read(A350Fixtures.OwnOf(File, A350Ewd.SystemDisplayClass)).State);

    [Fact]
    public void A_draw_that_trapped_or_is_missing_is_not_read()
    {
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.NotRead, null), A350RunwayConditionMenu.Read(null));
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.NotRead, null), A350RunwayConditionMenu.Read(Menu() with { Error = "failed" }));
    }

    // As a display tick hands the screen over (A350PfdMonitor.EcamDrawn): a reading. Dark is the reading's own ([A350-31]); a screen
    // shown on no unit, or one that could not be read, is not read. Never a guess.
    [Fact]
    public void A_reading_is_read_as_its_screen_stands()
    {
        Assert.Equal(new A350RunwayConditionMenu(A350RunwayMenuState.Open, 5),
            A350RunwayConditionMenu.Of(A350PfdMonitorTests.Lit(A350Screen.EngineWarning, Select(5))));
        Assert.Equal(A350RunwayMenuState.Dark, A350RunwayConditionMenu.Of(A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning)).State);
        Assert.Equal(A350RunwayMenuState.NotRead, A350RunwayConditionMenu.Of(A350PfdMonitorTests.Failed(A350Screen.EngineWarning)).State);
        Assert.Equal(A350RunwayMenuState.NotRead, A350RunwayConditionMenu.Of(null).State);
        var nowhere = new A350ScreenReading(A350Screen.EngineWarning, null, A350UnitState.On, false, A350ScreenReading.NotShown);
        Assert.Equal(A350RunwayMenuState.NotRead, A350RunwayConditionMenu.Of(nowhere).State);
    }

    // The knob takes a closed, dark or rowless menu only when two readings agree, and tells one reading from the next by the
    // instance: two reads that say the same are equal, and never one shared instance (which would read as one reading for ever).
    [Fact]
    public void Two_reads_that_say_the_same_are_equal_and_never_the_same_instance()
    {
        var pairs = new (A350RunwayConditionMenu First, A350RunwayConditionMenu Second)[]
        {
            (A350RunwayConditionMenu.Read(null), A350RunwayConditionMenu.Read(null)),
            (A350RunwayConditionMenu.Of(A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning)),
                A350RunwayConditionMenu.Of(A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning))),
            (A350RunwayConditionMenu.Read(A350Fixtures.OwnOf("v2_ewd_to_memo.json", A350Ewd.EngineWarningClass)),
                A350RunwayConditionMenu.Read(A350Fixtures.OwnOf("v2_ewd_to_memo.json", A350Ewd.EngineWarningClass))),
            (A350RunwayConditionMenu.Read(Select()), A350RunwayConditionMenu.Read(Select())),   // open, no cyan row
            (A350RunwayConditionMenu.Read(Menu()), A350RunwayConditionMenu.Read(Menu())),
        };
        Assert.All(pairs, pair =>
        {
            Assert.Equal(pair.First, pair.Second);
            Assert.NotSame(pair.First, pair.Second);
        });
        Assert.Equal(new[] { A350RunwayMenuState.NotRead, A350RunwayMenuState.Dark, A350RunwayMenuState.Closed, A350RunwayMenuState.Open, A350RunwayMenuState.Open },
            pairs.Select(pair => pair.First.State));
    }
}
