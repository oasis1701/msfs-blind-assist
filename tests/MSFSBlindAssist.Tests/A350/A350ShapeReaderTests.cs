using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>What the SD's symbols are told apart by (valves, pumps, needles, door shapes): a drawn shape's box and pattern.</summary>
public class A350ShapeReaderTests
{
    // A needle or a turned valve is a rotated pattern: the sprite is found by mapping the shape's centre back
    // into the image, and its turn is the pattern's angle.
    [Fact]
    public void A_rotated_sprite_maps_back_to_its_place_in_the_atlas_with_its_angle()
    {
        // 90 degrees: image x runs down the screen, image y runs left. The origin lands at (500, 100), so the sprite centred at
        // atlas (30, 40) lands at screen (500 - 40, 100 + 30) = (460, 130).
        var s = new DrawnShape("fill", 450, 120, 470, 140, 22)
            { PatternA = 0, PatternB = 1, PatternC = -1, PatternD = 0, PatternX = 500, PatternY = 100, PatternW = 2048, PatternH = 2048 };
        var (sx, sy) = A350ShapeReader.SpriteCentre(s);
        Assert.Equal(30, sx, 3);
        Assert.Equal(40, sy, 3);
        Assert.Equal(90, A350ShapeReader.AngleDegrees(s), 3);
    }

    [Fact]
    public void A_pattern_with_no_size_has_no_sprite()
    {
        var (sx, sy) = A350ShapeReader.SpriteCentre(new DrawnShape("fill", 0, 0, 10, 10, 22) { PatternA = 0, PatternD = 0 });
        Assert.True(float.IsNaN(sx) && float.IsNaN(sy));
    }

    [Theory]
    [InlineData(100, 50, 140, 53, A350Lie.Horizontal)]
    [InlineData(100, 50, 103, 90, A350Lie.Vertical)]
    [InlineData(100, 50, 140, 90, A350Lie.Slanted)]    // a stroke at an angle, a ring
    [InlineData(100, 50, 110, 55, A350Lie.Slanted)]    // too short to be a line
    [InlineData(100, 50, 100, 50, null)]
    [InlineData(100, 50, 90, 60, null)]
    [InlineData(float.NaN, 50, 140, 53, null)]
    public void A_strokes_box_says_which_way_it_lies(float x0, float y0, float x1, float y1, A350Lie? lie) =>
        Assert.Equal(lie, A350ShapeReader.Lie(new DrawnShape("stroke", x0, y0, x1, y1, 0)));
}
