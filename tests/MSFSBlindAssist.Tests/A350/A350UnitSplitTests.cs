using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350UnitSplitTests
{
    private static A350DrawCapture Unit(string name) => A350Fixtures.Capture(name + ".json");

    private static DrawnText Text(A350DrawCapture c, string text) => c.Texts.First(t => t.Text == text);

    [Fact]
    public void The_captains_pfd_reads_in_its_own_coordinates()
    {
        var split = A350UnitSplit.Split(Unit("v2_unit_inner_left_ground"));
        Assert.Equal(2, split.Count);
        var (display, own) = split[0];
        Assert.Equal("PFD", display.Class);
        var spd = Text(own, "SPD");
        Assert.InRange(spd.X, 116.5f, 117.5f);
        Assert.InRange(spd.Y, 395.5f, 396.5f);
        Assert.All(own.Texts, t => Assert.Equal(display.Ptr, t.Display));
    }

    [Fact]
    public void Both_mfds_put_POSITION_at_the_same_own_coordinates()
    {
        var split = A350UnitSplit.Split(Unit("v2_unit_center_lower_ground"));
        Assert.Equal(2, split.Count);
        foreach (var (_, own) in split)
        {
            var p = Text(own, "POSITION");
            Assert.InRange(p.X, 307f, 308f);
            Assert.InRange(p.Y, 85f, 86f);
        }
    }

    [Theory]
    [InlineData("v2_unit_inner_left_off")]
    [InlineData("v2_unit_outer_right_failed")]
    [InlineData("v2_unit_inner_left_starting")]
    public void A_unit_that_drew_nothing_gives_no_display(string fixture)
    {
        var unit = Unit(fixture);
        Assert.NotEmpty(unit.Shapes!);   // its own background fill is recorded, and belongs to no display
        Assert.Empty(A350UnitSplit.Split(unit));
    }

    [Fact]
    public void A_moved_display_reads_at_the_same_coordinates()
    {
        var home = A350UnitSplit.Split(Unit("v2_unit_inner_left_ground")).Single(s => s.Display.Class == "PFD");
        var moved = A350UnitSplit.Split(Unit("v2_unit_outer_left_inner_left_off")).Single(s => s.Display.Class == "PFD");
        Assert.True(moved.Display.OriginX > home.Display.OriginX);   // the right half there, the left half at home
        var homeTexts = home.Own.Texts.Where(t => t.Text.Length > 0).ToList();
        Assert.NotEmpty(homeTexts);
        var movedTexts = moved.Own.Texts.Where(t => t.Text.Length > 0).ToList();
        foreach (var t in homeTexts)
            Assert.Contains(movedTexts, m => m.Text == t.Text && Math.Abs(m.X - t.X) <= 0.5f && Math.Abs(m.Y - t.Y) <= 0.5f);
    }

    [Fact]
    public void Both_blank_halves_share_one_number_and_each_gets_it()
    {
        // One BLANK display serves every blank half: the two entries of Displays carry the same number.
        var unit = Unit("v2_unit_outer_left_ground");
        var split = A350UnitSplit.Split(unit);
        Assert.Equal(unit.Displays!.Count, split.Count);
        Assert.Equal(2, split.Count);
        Assert.Equal(split[0].Display.Ptr, split[1].Display.Ptr);
        Assert.Equal(split[0].Own.Texts.Count, split[1].Own.Texts.Count);
        Assert.Equal(split[0].Own.Shapes!.Count, split[1].Own.Shapes!.Count);
    }

    [Fact]
    public void A_blank_half_does_not_darken_its_neighbour()
    {
        var lit = new DrawnDisplay(100, "PFD", -9, 0, 1);
        var blank = new DrawnDisplay(200, "BLANK", 841, 0, 1);
        var unit = new A350DrawCapture("DU", new[] { new DrawnText("SPD", 108, 396, 117, 396, 1, null) { Display = 100 } },
            Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 0)
        { Displays = new[] { lit, blank }, Shapes = Array.Empty<DrawnShape>() };
        var split = A350UnitSplit.Split(unit);
        Assert.Equal(2, split.Count);
        Assert.False(A350UnitSplit.DrewNothing(split[0].Own));
        Assert.True(A350UnitSplit.DrewNothing(split[1].Own));
        Assert.Equal("SPD", split[0].Own.Texts.Single().Text);
    }

    [Fact]
    public void A_different_translation_gives_the_same_own_coordinates()
    {
        A350DrawCapture Make(float ox, float oy, float s, int ptr)
        {
            float G(float v, float o) => v * s + o;
            return new A350DrawCapture("DU",
                new[] { new DrawnText("SPD", G(117, ox), G(396, oy), 0, 0, 1, null) { Display = ptr },
                        new DrawnText("under", G(5, ox), G(6, oy), 0, 0, 1, null) { Display = 0 } },
                new[] { new DrawnFrame(G(10, ox), G(20, oy), 30 * s, 40 * s, false, null) { Display = ptr } },
                new[] { new DrawnElement(1, "Box", G(1, ox), G(2, oy), 3 * s, 4 * s, G(5, ox), G(6, oy), 0) { Display = ptr } }, null, 0)
            {
                Displays = new[] { new DrawnDisplay(ptr, "PFD", ox, oy, s) },
                Shapes = new[] { new DrawnShape("fill", G(7, ox), G(8, oy), G(9, ox), G(10, oy), 0) { Display = ptr } },
            };
        }
        var a = A350UnitSplit.Split(Make(-9, 0, 1, 7)).Single().Own;
        var b = A350UnitSplit.Split(Make(841, 30, 2, 9)).Single().Own;
        Assert.Equal(117, a.Texts.Single().X, 3); Assert.Equal(396, a.Texts.Single().Y, 3);
        Assert.Equal(a.Texts.Single().X, b.Texts.Single().X, 3);
        Assert.Equal(a.Texts.Single().Y, b.Texts.Single().Y, 3);
        Assert.Single(a.Texts);   //the unit's own text belongs to no display
        var fa = a.Frames.Single(); var fb = b.Frames.Single();
        Assert.Equal((fa.X, fa.Y, fa.W, fa.H), (fb.X, fb.Y, fb.W, fb.H));
        Assert.Equal((10f, 20f, 30f, 40f), (fa.X, fa.Y, fa.W, fa.H));
        var ea = a.Elements.Single(); var eb = b.Elements.Single();
        Assert.Equal((ea.RectX, ea.RectY, ea.RectW, ea.RectH, ea.X, ea.Y), (eb.RectX, eb.RectY, eb.RectW, eb.RectH, eb.X, eb.Y));
        var sa = a.Shapes!.Single(); var sb = b.Shapes!.Single();
        Assert.Equal((sa.X0, sa.Y0, sa.X1, sa.Y1), (sb.X0, sb.Y0, sb.X1, sb.Y1));
        Assert.Equal((7f, 8f, 9f, 10f), (sa.X0, sa.Y0, sa.X1, sa.Y1));
    }

    [Fact]
    public void An_element_keeps_pointing_at_its_first_text()
    {
        var d1 = new DrawnDisplay(1, "FMGS", 0, 0, 1);
        var d2 = new DrawnDisplay(2, "FMGS", 100, 0, 1);
        var texts = new[]
        {
            new DrawnText("a", 1, 1, 1, 1, 1, null) { Display = 1 },
            new DrawnText("b", 101, 1, 1, 1, 1, null) { Display = 2 },
            new DrawnText("c", 102, 1, 2, 1, 1, null) { Display = 2 },
        };
        var els = new[] { new DrawnElement(9, "Field", 100, 0, 5, 5, 100, 0, 1) { Display = 2 } };
        var unit = new A350DrawCapture("DU", texts, Array.Empty<DrawnFrame>(), els, null, 0) { Displays = new[] { d1, d2 } };
        var own = A350UnitSplit.Split(unit)[1].Own;
        Assert.Equal(new[] { "b", "c" }, own.Texts.Select(t => t.Text));
        Assert.Equal(0, own.Elements.Single().TextStart);
    }

    [Fact]
    public void An_old_capture_without_displays_splits_to_nothing()
    {
        var old = new A350DrawCapture("DU", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 0);
        Assert.Empty(A350UnitSplit.Split(old));
    }
}
