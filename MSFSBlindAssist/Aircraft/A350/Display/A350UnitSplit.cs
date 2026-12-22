namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>Cuts one display unit's recorded draw into the displays it hosts, each in its own coordinates (pure).</summary>
public static class A350UnitSplit
{
    /// <summary>One entry per entry of <c>unit.Displays</c>, in that order (the first is the left half, the second the right).
    /// Each display's records get its origin subtracted and its scale divided out, texts, frames, elements and shapes alike
    /// (<c>LocalX</c>/<c>LocalY</c> untouched). The origin and scale come from the capture's <c>Displays</c>, never from a
    /// constant. Records whose <c>Display</c> is 0 belong to no display and appear in none. A unit that started no display
    /// (off, starting, failed, or a capture saved before displays were tracked) gives an empty list.
    /// Both blank halves of a unit carry the same display number (one BLANK display serves every blank half), so two entries
    /// can share a number: each then gets that number's records, as it is the same display's draw.</summary>
    public static IReadOnlyList<(DrawnDisplay Display, A350DrawCapture Own)> Split(A350DrawCapture unit)
    {
        var result = new List<(DrawnDisplay, A350DrawCapture)>();
        if (unit.Displays is null) return result;
        foreach (var d in unit.Displays)
            result.Add((d, Cut(unit, d)));
        return result;
    }

    /// <summary>A display's own capture drew nothing: no text, frame, element or shape.</summary>
    public static bool DrewNothing(A350DrawCapture c) =>
        c.Texts.Count == 0 && c.Frames.Count == 0 && c.Elements.Count == 0 && (c.Shapes?.Count ?? 0) == 0;

    private static A350DrawCapture Cut(A350DrawCapture unit, DrawnDisplay d)
    {
        float ox = d.OriginX, oy = d.OriginY, s = d.Scale;
        float X(float v) => (v - ox) / s;
        float Y(float v) => (v - oy) / s;

        var texts = new List<DrawnText>();
        var keptBefore = new int[unit.Texts.Count + 1];   // texts kept among the first i, for an element's TextStart
        for (int i = 0; i < unit.Texts.Count; i++)
        {
            keptBefore[i] = texts.Count;
            var t = unit.Texts[i];
            if (t.Display == d.Ptr) texts.Add(t with { X = X(t.X), Y = Y(t.Y) });
        }
        keptBefore[unit.Texts.Count] = texts.Count;

        var frames = unit.Frames.Where(f => f.Display == d.Ptr)
            .Select(f => f with { X = X(f.X), Y = Y(f.Y), W = f.W / s, H = f.H / s }).ToList();

        var elements = unit.Elements.Where(e => e.Display == d.Ptr)
            .Select(e => e with
            {
                RectX = X(e.RectX), RectY = Y(e.RectY), RectW = e.RectW / s, RectH = e.RectH / s,
                X = X(e.X), Y = Y(e.Y),
                TextStart = keptBefore[Math.Clamp(e.TextStart, 0, unit.Texts.Count)],
            }).ToList();

        var shapes = unit.Shapes?.Where(p => p.Display == d.Ptr).Select(p => p with
        {
            X0 = X(p.X0), Y0 = Y(p.Y0), X1 = X(p.X1), Y1 = Y(p.Y1),
            PatternA = p.PatternA / s, PatternB = p.PatternB / s, PatternC = p.PatternC / s, PatternD = p.PatternD / s,
            PatternX = X(p.PatternX), PatternY = Y(p.PatternY), PatternW = p.PatternW / s, PatternH = p.PatternH / s,
        }).ToList();

        return new A350DrawCapture(unit.Gauge, texts, frames, elements, unit.Error, unit.Milliseconds)
        {
            Shapes = shapes,
            // Its own coordinates have their origin at (0, 0) and a unit step.
            Displays = new[] { d with { OriginX = 0, OriginY = 0, Scale = 1 } },
        };
    }
}
