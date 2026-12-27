namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A drawn colour, four floats from 0 to 1.</summary>
public readonly record struct A350Rgba(float R, float G, float B, float A)
{
    private static readonly (string Name, float R, float G, float B)[] Named =
    {
        ("green", 0, 1, 0), ("amber", 1, 0.6f, 0), ("cyan", 0, 1, 1), ("magenta", 1, 0, 1),
        ("white", 1, 1, 1), ("red", 1, 0, 0), ("yellow", 1, 1, 0), ("grey", 0.5f, 0.5f, 0.5f), ("black", 0, 0, 0),
        // The A350's soft magenta (the LS block's; the vertical display's MSA and MORA, 0.90 0.53 0.90, nearer white
        // than pure magenta): a sighted pilot's pink-magenta. After the pure one, so a name still maps back to it.
        ("magenta", 1, 0.47f, 0.91f),
        // The RMP's green (ILS ACTIVE, the transponder's AUTO, the datalink pages' values): nearer grey than pure green, and grey is what
        // the RMP draws a key in that does nothing. The ND's light green of low terrain (0.46, 1, 0.46) reads green by it too.
        ("green", 0.31f, 0.73f, 0.28f),
    };

    /// <summary>Colours the nearest name gets wrong, each by its own figures alone: the A350's yellow (the temporary flight plan's), nearer
    /// white than pure yellow, and the dark one of the airport map's taxiway names, nearer grey.</summary>
    private static readonly (string Name, float R, float G, float B)[] Exact = { ("yellow", 1, 0.94f, 0.52f), ("yellow", 0.71f, 0.667f, 0.282f) };

    private const float ExactSlack = 0.015f;

    /// <summary>A named colour back as a colour (white for an unknown name), so a text re-built from a cell keeps
    /// the colour it was read with: every name <see cref="NameOf"/> gives maps back to itself.</summary>
    public static A350Rgba Of(string name)
    {
        foreach (var (n, r, g, b) in Named)
            if (n == name) return new A350Rgba(r, g, b, 1);
        return new A350Rgba(1, 1, 1, 1);
    }

    /// <summary>The nearest ECAM colour by RGB distance ("?" for no colour).</summary>
    public static string NameOf(A350Rgba? c)
    {
        if (c is not A350Rgba v) return "?";
        foreach (var (n, r, g, b) in Exact)
            if (Math.Abs(v.R - r) <= ExactSlack && Math.Abs(v.G - g) <= ExactSlack && Math.Abs(v.B - b) <= ExactSlack) return n;
        string best = "?"; float bd = float.MaxValue;
        foreach (var (n, r, g, b) in Named)
        {
            float d = (v.R - r) * (v.R - r) + (v.G - g) * (v.G - g) + (v.B - b) * (v.B - b);
            if (d < bd) { bd = d; best = n; }
        }
        return best;
    }
}

/// <summary>A text a display draws: its place on the screen, its place in its own part of it, a number telling the surface it is
/// drawn on, and its colour.</summary>
public sealed record DrawnText(string Text, float X, float Y, float LocalX, float LocalY, int Ctx, A350Rgba? Colour)
{
    public string ColourName => A350Rgba.NameOf(Colour);

    /// <summary>Drawn outside the part of the screen that shows: not on the screen. The PFD's tape labels scroll beyond
    /// their window this way (live 2026-10-30). Captures from before this was tracked read false.</summary>
    public bool Clipped { get; init; }

    /// <summary>The hosted display that drew it, by its number, 0 outside one (<see cref="DrawnDisplay"/>).
    /// Captures from before displays were tracked read 0.</summary>
    public int Display { get; init; }
}

/// <summary>A frame: the ECAM selection box is a cyan wide frame.</summary>
public sealed record DrawnFrame(float X, float Y, float W, float H, bool Wide, A350Rgba? Colour)
{
    /// <summary>The hosted display that drew it, 0 outside one (<see cref="DrawnText.Display"/>).</summary>
    public int Display { get; init; }
}

/// <summary>A UI element a display draws (an MFD field, button or dropdown): a number telling it from the others, its class, its
/// rectangle and where it lands; <see cref="TextStart"/> is the index of the first text drawn after it.</summary>
public sealed record DrawnElement(int Ptr, string Class, float RectX, float RectY, float RectW, float RectH, float X, float Y, int TextStart)
{
    /// <summary>The hosted display that drew it, 0 outside one (<see cref="DrawnText.Display"/>).</summary>
    public int Display { get; init; }
}

/// <summary>One shape a display draws (a valve, a pump, a needle, a door): its kind ("fill", "stroke", "triangles"), the box
/// it covers on the gauge, the image it is painted with (0 for a plain colour) and its colour.</summary>
public sealed record DrawnShape(string Kind, float X0, float Y0, float X1, float Y1, int Image, A350Rgba? Colour = null)
{
    // An image paint's pattern: where the image's origin lands and its drawn size. With the shape's box they say which
    // sprite of an atlas was drawn (a pump running or off, a valve open or closed).
    /// <summary>The pattern's transform (x' = A x + C y + X, y' = B x + D y + Y).</summary>
    public float PatternA { get; init; } = 1;
    public float PatternB { get; init; }
    public float PatternC { get; init; }
    public float PatternD { get; init; } = 1;
    public float PatternX { get; init; }
    public float PatternY { get; init; }
    public float PatternW { get; init; }
    public float PatternH { get; init; }

    /// <summary>The hosted display that drew it, 0 outside one (<see cref="DrawnDisplay"/>).</summary>
    public int Display { get; init; }
}

/// <summary>A display a unit hosts (a PFD, an ND, …): its number, its class ("?" when it is not known), and where on the unit
/// its (0, 0) lies and how long the unit makes a step of it: the display's own coordinates are (X - OriginX) / Scale.</summary>
public sealed record DrawnDisplay(int Ptr, string Class, float OriginX, float OriginY, float Scale);

/// <summary>Everything one display showed, or the error that stopped it.</summary>
public sealed record A350DrawCapture(
    string Gauge, IReadOnlyList<DrawnText> Texts, IReadOnlyList<DrawnFrame> Frames,
    IReadOnlyList<DrawnElement> Elements, string? Error, double Milliseconds)
{
    /// <summary>The one set of JSON options every capture is saved and loaded with (the test fixtures): a display can
    /// hold a coordinate that is not finite (a live 2.0.0 ND, 2026-12-19), which the default options refuse to write, so infinity and
    /// NaN go as the named literals and read back as they were; text is written unescaped. A capture with no such literal loads as
    /// with the default options.</summary>
    public static System.Text.Json.JsonSerializerOptions Json { get; } = new()
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public bool Ok => Error == null;

    /// <summary>The reading caught the aircraft mid-change [A350-2], so the same display from a fresh reading usually draws. With an
    /// <see cref="Error"/>, or, set by the app's display service, on a draw that is <see cref="Ok"/> but holds a torn text or shapes
    /// still turned out of place [A350-58].</summary>
    public bool Torn { get; init; }

    /// <summary>With an <see cref="Error"/>: what the log keeps beside it.</summary>
    public string? Detail { get; init; }

    /// <summary>The shapes drawn; null in a capture saved without them.</summary>
    public IReadOnlyList<DrawnShape>? Shapes { get; init; }

    /// <summary>The hosted displays that drew, in draw order; each record's <c>Display</c> names one of them or is 0. Empty for a
    /// display that hosts none (a gauge such as the FCU); null in a capture saved before displays were tracked.</summary>
    public IReadOnlyList<DrawnDisplay>? Displays { get; init; }
}
