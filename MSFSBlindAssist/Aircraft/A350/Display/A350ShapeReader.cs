namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>Which way a stroke's box lies on screen (<see cref="A350ShapeReader.Lie"/>).</summary>
public enum A350Lie { Horizontal, Vertical, Slanted }

/// <summary>What a drawn shape's box and pattern say (<see cref="DrawnShape"/>): its size, its place, which way it lies, which
/// sprite it is. Pure.</summary>
public static class A350ShapeReader
{
    /// <summary>Where the shape's centre comes from in its image, in pattern units (the atlas's pixels when the
    /// pattern is drawn at the image's own size): which sprite it is, however it is turned.</summary>
    public static (float X, float Y) SpriteCentre(DrawnShape s)
    {
        float cx = (s.X0 + s.X1) / 2 - s.PatternX, cy = (s.Y0 + s.Y1) / 2 - s.PatternY;
        float det = s.PatternA * s.PatternD - s.PatternB * s.PatternC;
        if (Math.Abs(det) < 1e-6f) return (float.NaN, float.NaN);
        return ((s.PatternD * cx - s.PatternC * cy) / det, (-s.PatternB * cx + s.PatternA * cy) / det);
    }

    /// <summary>How far the pattern is turned, in degrees clockwise on screen (a needle's or a valve's turn).</summary>
    public static float AngleDegrees(DrawnShape s) => MathF.Atan2(s.PatternB, s.PatternA) * 180 / MathF.PI;

    // A 2.0.0 system page draws its symbols as plain strokes (no atlas): a capture keeps each stroke's box only, so a symbol is read
    // from its boxes' places, sizes and colours (plan v2-05 Task 5).

    /// <summary>The centre of the shape's box.</summary>
    public static (float X, float Y) Centre(DrawnShape s) => ((s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2);

    public static float Width(DrawnShape s) => s.X1 - s.X0;

    public static float Height(DrawnShape s) => s.Y1 - s.Y0;

    /// <summary>The widest a straight stroke's box is across it: a 3 px line (measured on every 2.0.0 system page: valve and pump bars,
    /// flow lines).</summary>
    public const float ThinAcross = 6;

    /// <summary>Which way a stroke's box lies: <see cref="A350Lie.Horizontal"/> or <see cref="A350Lie.Vertical"/> for a thin box (at most
    /// <see cref="ThinAcross"/> across and at least four times as long), <see cref="A350Lie.Slanted"/> for any other box (a straight
    /// stroke at an angle, a ring), null for a box with no size or no number.</summary>
    public static A350Lie? Lie(DrawnShape s)
    {
        float w = Width(s), h = Height(s);
        if (!float.IsFinite(w) || !float.IsFinite(h) || w < 0 || h < 0 || (w == 0 && h == 0)) return null;
        if (h <= ThinAcross && w >= 4 * h) return A350Lie.Horizontal;
        if (w <= ThinAcross && h >= 4 * w) return A350Lie.Vertical;
        return A350Lie.Slanted;
    }
}
