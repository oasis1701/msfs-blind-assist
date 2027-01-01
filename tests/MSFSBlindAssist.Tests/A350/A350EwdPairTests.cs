using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The E/WD and SD readers read the center upper unit's two screens paired (A350Ewd.Pair, plan v2-05 Task 9), each in its own
// coordinates. These were the tests of composing the 1.2.8 gauges, which plan v2-10 took out with the last of 1.2.8.
public class A350EwdPairTests
{
    private const int Ptr = 7;

    private static DrawnText Text(string text, float x, float y) => new(text, x, y, x, y, 0, A350Rgba.Of("white")) { Display = Ptr };

    /// <summary>A display's own capture of these texts (origin 0, 0).</summary>
    private static A350DrawCapture Own(params DrawnText[] texts) =>
        new("DU_A350", texts, Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)
        {
            Shapes = Array.Empty<DrawnShape>(),
            Displays = new[] { new DrawnDisplay(Ptr, "?", 0, 0, 1) },
        };

    /// <summary>A screen on <paramref name="on"/> (its home unit by default), lit unless its capture drew nothing.</summary>
    private static A350ScreenReading Shown(A350Screen screen, A350DrawCapture own, A350Unit? on = null, A350Half half = A350Half.Left)
    {
        var unit = on ?? A350UnitTables.HomeOf(screen);
        return new(screen, new A350ShownDisplay(screen, unit, half, own, 0, 0, 1), A350UnitState.On, A350UnitSplit.DrewNothing(own),
            A350UnitTables.Elsewhere(screen, unit));
    }

    private static A350ScreenReading Dark(A350Screen screen) => new(screen, null, A350UnitState.Off, true, null);

    private static float XOf(A350DrawCapture c, string text) => c.Texts.Single(t => t.Text == text).X;

    // Measured (Task 5, v2_unit_center_upper_ground): the center upper unit's left display is the engine and warning display (type 5,
    // class EWD: the engine block, the system page and the permanent data), its right one the system display (type 6, class SD: the
    // ATC mailbox and the warning display). Its readers read the two in their own coordinates, paired.
    [Fact]
    public void The_center_upper_unit_pairs_its_two_displays()
    {
        var split = A350UnitSplit.Split(A350Fixtures.Capture("v2_unit_center_upper_ground.json"));
        Assert.Equal(new[] { "EWD", "SD" }, split.Select(s => s.Display.Class));
        var pair = A350Ewd.Pair(new[]
        {
            Shown(A350Screen.EngineWarning, split[0].Own), Shown(A350Screen.SystemDisplay, split[1].Own, half: A350Half.Right),
        })!;
        Assert.Equal(new[] { A350Ewd.EngineWarningClass, A350Ewd.SystemDisplayClass }, pair.Displays!.Select(d => d.Class));
        Assert.Equal(split[0].Own.Texts.Count + split[1].Own.Texts.Count, pair.Texts.Count);
    }

    // A dark screen is an empty part of the pair (A350Ewd.Pair, which the E/WD and SD readers take since plan v2-05 Task 9), and the
    // other screen still reads, in its own coordinates.
    [Fact]
    public void A_dark_screen_composes_to_an_empty_part()
    {
        var sd = Shown(A350Screen.SystemDisplay, Own(Text("W", 20, 10)), half: A350Half.Right);
        // Dark with no display started, and dark with a display whose own draw recorded nothing: the engine display's part is empty.
        foreach (var ewd in new[] { Dark(A350Screen.EngineWarning), Shown(A350Screen.EngineWarning, Own()) })
        {
            var pair = A350Ewd.Pair(new[] { ewd, sd });
            Assert.NotNull(pair);
            Assert.Equal(20f, Assert.Single(pair!.Texts).X);
        }
        // Both dark: an empty pair, still a picture of it (nothing shown), never "not read".
        var none = A350Ewd.Pair(new[] { Dark(A350Screen.EngineWarning), Dark(A350Screen.SystemDisplay) });
        Assert.NotNull(none);
        Assert.True(none!.Ok);
        Assert.True(A350UnitSplit.DrewNothing(none));
    }

    // VIEW OFFSIDE or a unit switched off: the display is read where it is shown, in its own coordinates.
    [Fact]
    public void A_screen_shown_elsewhere_still_composes()
    {
        var ewd = Shown(A350Screen.EngineWarning, Own(Text("N1", 117, 396)), on: A350Unit.CenterLower, half: A350Half.Right);
        var sd = Shown(A350Screen.SystemDisplay, Own(Text("W", 20, 10)), half: A350Half.Right);
        Assert.Equal("On the center lower screen.", ewd.Said);
        var pair = A350Ewd.Pair(new[] { ewd, sd })!;
        Assert.Equal(117f, XOf(pair, "N1"));
        Assert.Equal(20f, XOf(pair, "W"));
    }

    // Resolution 2: a part that could not be read leaves no true picture (the unit lacking its warning display would read as "No
    // messages"): nothing is paired, and the caller does as it did for a failed draw.
    [Fact]
    public void A_part_that_could_not_be_read_composes_nothing()
    {
        var ewd = Shown(A350Screen.EngineWarning, Own(Text("N1", 100, 50)));
        var failed = new A350ScreenReading(A350Screen.SystemDisplay, null, A350UnitState.Unknown, false, A350ScreenReading.Unreadable);
        Assert.True(failed.Failed);
        Assert.Null(A350Ewd.Pair(new[] { ewd, failed }));
        Assert.Null(A350Ewd.Pair(new A350ScreenReading?[] { ewd, null }));
        Assert.Null(A350Ewd.Pair(new[] { ewd }));
        Assert.Null(A350Ewd.Pair(Array.Empty<A350ScreenReading>()));
    }

    // Resolution 3: everything a reader consumes is kept, not only the texts, each record in its own screen's coordinates and tagged
    // with its display, so the unit splitter takes the pair apart again.
    [Fact]
    public void Every_record_of_the_right_part_is_shifted()
    {
        var left = Own(Text("L", 10, 20)) with
        {
            Frames = new[] { new DrawnFrame(1, 2, 3, 4, false, null) { Display = Ptr } },
            Elements = new[] { new DrawnElement(100, "Button", 5, 6, 7, 8, 9, 10, 0) { Display = Ptr } },
        };
        var right = Own(Text("R1", 30, 40) with { Display = 8 }, Text("R2", 31, 41) with { Display = 8 }) with
        {
            Frames = new[] { new DrawnFrame(11, 12, 13, 14, true, A350Rgba.Of("cyan")) { Display = 8 } },
            Elements = new[] { new DrawnElement(200, "Field", 15, 16, 17, 18, 19, 20, 1) { Display = 8 } },
            Shapes = new[] { new DrawnShape("fill", 21, 22, 23, 24, 3) { PatternX = 25, PatternY = 26, PatternW = 27, PatternH = 28, Display = 8 } },
            Displays = new[] { new DrawnDisplay(8, "SD", 0, 0, 1) },
        };
        var pair = A350Ewd.Pair(new[] { Shown(A350Screen.EngineWarning, left), Shown(A350Screen.SystemDisplay, right) })!;

        Assert.Equal(new[] { 10f, 30f, 31f }, pair.Texts.Select(t => t.X));   // each in its own screen's coordinates, unmoved
        Assert.Equal(new[] { 20f, 40f, 41f }, pair.Texts.Select(t => t.Y));
        Assert.Equal(new[] { 10f, 30f, 31f }, pair.Texts.Select(t => t.LocalX));   // where the aircraft put it, untouched

        Assert.Equal(new[] { (1f, 2f, 3f, 4f), (11f, 12f, 13f, 14f) }, pair.Frames.Select(f => (f.X, f.Y, f.W, f.H)));

        var (ewdElement, sdElement) = (pair.Elements[0], pair.Elements[1]);
        Assert.Equal((5f, 9f, 0), (ewdElement.RectX, ewdElement.X, ewdElement.TextStart));
        Assert.Equal((15f, 16f, 17f, 18f, 19f, 20f), (sdElement.RectX, sdElement.RectY, sdElement.RectW, sdElement.RectH, sdElement.X, sdElement.Y));
        Assert.Equal("R2", pair.Texts[sdElement.TextStart].Text);   // still the text drawn after it

        var shape = Assert.Single(pair.Shapes!);
        Assert.Equal((21f, 22f, 23f, 24f), (shape.X0, shape.Y0, shape.X1, shape.Y1));
        Assert.Equal((25f, 26f, 27f, 28f), (shape.PatternX, shape.PatternY, shape.PatternW, shape.PatternH));

        // The displays it holds, both at their own origin: the unit splitter takes the pair apart again.
        Assert.Equal(new[] { A350Ewd.EngineWarningClass, A350Ewd.SystemDisplayClass }, pair.Displays!.Select(d => d.Class));
        Assert.Equal(new[] { 0f, 0f }, pair.Displays!.Select(d => d.OriginX));
        var again = A350UnitSplit.Split(pair);
        Assert.Equal(left.Texts.Select(t => (t.Text, t.X, t.Y)), again[0].Own.Texts.Select(t => (t.Text, t.X, t.Y)));
        Assert.Equal(right.Texts.Select(t => (t.Text, t.X, t.Y)), again[1].Own.Texts.Select(t => (t.Text, t.X, t.Y)));
        Assert.Equal(right.Elements.Select(e => (e.RectX, e.X, e.Y)), again[1].Own.Elements.Select(e => (e.RectX, e.X, e.Y)));
    }
}
