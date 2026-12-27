namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A good draw whose shapes all lie off their place, its texts and elements on theirs (pure): the shapes take the canvas's own
/// place, which is left over from the drawing before when the reading falls into the aircraft's own drawing [A350-58]. 74 of 1,541
/// recordings of 2026-12-24 and 25 were so, by 9 px, by half a unit (841 px), or turned as the horizon or a needle was. A state read from
/// a shape (a check, a highlight, the open notepad) then counted as gone.</summary>
public static class A350ShapesPlace
{
    /// <summary>What each display paints first, its background from (0, 0), as wide and high as in every recording. A gauge not named is
    /// left as it is.</summary>
    private static readonly IReadOnlyDictionary<string, (float W, float H)[]> Backgrounds = new Dictionary<string, (float, float)[]>(StringComparer.Ordinal)
    {
        ["DU_A350"] = new[] { (1644f, 1024f), (1638f, 1024f) },
        ["HUD"] = new[] { (1600f, 1280f) },
        ["ISIS"] = new[] { (300f, 300f) },
        ["SFD"] = new[] { (300f, 300f) },
        ["SND"] = new[] { (300f, 300f) },
        ["RMP"] = new[] { (1087f, 675f) },
        ["FCU"] = new[] { (512f, 512f) },
    };

    private const float Near = 1.5f;

    /// <summary>The draw with its shapes back in their place; torn, so asked for once more, when they are turned too: a turn cannot be
    /// undone from the boxes round the shapes.</summary>
    public static A350DrawCapture Corrected(A350DrawCapture capture)
    {
        if (!capture.Ok || capture.Shapes is not { Count: > 0 } shapes || shapes[0] is not { Kind: "fill", Image: 0 } first
            || !Backgrounds.TryGetValue(capture.Gauge, out var sizes)
            || MathF.Abs(first.X0) < 0.5f && MathF.Abs(first.Y0) < 0.5f)
            return capture;
        float dx = first.X0, dy = first.Y0, w = first.X1 - dx, h = first.Y1 - dy;
        if (!sizes.Any(s => MathF.Abs(s.W - w) <= Near && MathF.Abs(s.H - h) <= Near)) return capture with { Torn = true };
        return capture with
        {
            Shapes = shapes.Select(s => s with
            {
                X0 = s.X0 - dx, Y0 = s.Y0 - dy, X1 = s.X1 - dx, Y1 = s.Y1 - dy,
                // A picture's shape records no pattern.
                PatternX = s.PatternW > 0 ? s.PatternX - dx : s.PatternX, PatternY = s.PatternW > 0 ? s.PatternY - dy : s.PatternY,
            }).ToList(),
        };
    }
}
