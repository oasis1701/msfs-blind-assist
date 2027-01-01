using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>What one display draws that changes no line Blind Assist reads.</summary>
/// <param name="Texts">Texts nothing is read of.</param>
/// <param name="Repeated">Texts that change nothing when taken away, though their words are in a line: drawn twice, or a name the reader
/// says itself.</param>
/// <param name="Shapes">Shapes, frames and controls, alike ones on one line with how many there are.</param>
/// <param name="LeftOut">How many were not looked at: off the screen, clipped, clear or black, or the letters of a text.</param>
internal sealed record GapReport(IReadOnlyList<string> Texts, IReadOnlyList<string> Repeated, IReadOnlyList<string> Shapes, int LeftOut);

/// <summary>
/// Finds the unread parts of a display by trying (pure): each text and shape is taken away in turn and the display read again; where
/// every line stays the same, no line rests on it. The readers need tell nothing of their own, so it works for all of them. What it
/// cannot see: a thing drawn twice hides its twin, a shape read only by its presence counts as read whatever its place says, and a
/// line that is wrong is still a line.
/// </summary>
internal static class CaptureGaps
{
    public static GapReport Of(A350DrawCapture own, Func<A350DrawCapture, IReadOnlyList<string>> reader)
    {
        var said = reader(own);
        string all = Plain(string.Join(" ", said));
        var numbers = said.SelectMany(l => l.Split(' ', ',', ';', ':', '/', '(', ')')).ToHashSet(StringComparer.Ordinal);
        bool Same(A350DrawCapture without)
        {
            try { return reader(without).SequenceEqual(said); }
            catch (Exception) { return false; }   // a reader that needs it reads it
        }

        int leftOut = 0;
        var texts = new List<string>();
        var repeated = new List<string>();
        for (int i = 0; i < own.Texts.Count; i++)
        {
            var t = own.Texts[i];
            if (string.IsNullOrWhiteSpace(t.Text)) continue;
            if (!CaptureScreen.Shows(own, t)) { leftOut++; continue; }
            // Emptied, not removed: an element's first text is told by its number.
            if (!Same(own with { Texts = Replaced(own.Texts, i, t with { Text = "" }) })) continue;
            string words = Plain(t.Text);
            bool inLine = words.All(char.IsDigit) ? numbers.Contains(t.Text.Trim())   // "20" is not in "2000"
                : words.Length > 1 && all.Contains(words, StringComparison.Ordinal);
            (inLine ? repeated : texts)
                .Add(FormattableString.Invariant($"\"{t.Text.Trim()}\" {t.ColourName} at {t.X:0}, {t.Y:0}"));
        }

        var kinds = new List<(string Kind, bool Loud, string At)>();
        var shapes = own.Shapes ?? Array.Empty<DrawnShape>();
        for (int i = 0; i < shapes.Count; i++)
        {
            var s = shapes[i];
            if (!CaptureScreen.Shows(own, s) || CaptureScreen.IsGlyphs(own, s) || s.Image == 0 && A350Rgba.NameOf(s.Colour) == "black") { leftOut++; continue; }
            if (Same(own with { Shapes = Without(shapes, i) }))
                kinds.Add((Describe(s), A350Rgba.NameOf(s.Colour) is "red" or "amber", At(s.X0, s.Y0)));
        }
        for (int i = 0; i < own.Frames.Count; i++)
        {
            var f = own.Frames[i];
            if (Same(own with { Frames = Without(own.Frames, i) }))
                kinds.Add((FormattableString.Invariant($"frame {A350Rgba.NameOf(f.Colour)} {f.W:0} by {f.H:0}"), false, At(f.X, f.Y)));
        }
        for (int i = 0; i < own.Elements.Count; i++)
        {
            var e = own.Elements[i];
            if (e.RectW <= 0 || e.RectH <= 0) { leftOut++; continue; }
            if (Same(own with { Elements = Without(own.Elements, i) }))
                kinds.Add((FormattableString.Invariant($"control {e.Class} {e.RectW:0} by {e.RectH:0}"), false, At(e.X, e.Y)));
        }
        var grouped = kinds.GroupBy(k => (k.Kind, k.Loud)).OrderByDescending(g => g.Key.Loud).ThenBy(g => g.Count())
            .Select(g => g.Count() == 1 ? $"{g.Key.Kind} at {g.First().At}"
                : string.Create(CultureInfo.InvariantCulture, $"{g.Key.Kind}, {g.Count()} of them, the first at {g.First().At}")).ToList();
        return new GapReport(texts, repeated, grouped, leftOut);
    }

    private static string At(float x, float y) => FormattableString.Invariant($"{x:0}, {y:0}");

    private static string Describe(DrawnShape s)
    {
        string size = FormattableString.Invariant($"{A350ShapeReader.Width(s):0} by {A350ShapeReader.Height(s):0}");
        if (s.Image == 0) return $"{s.Kind} {A350Rgba.NameOf(s.Colour)} {size}";
        var (x, y) = A350ShapeReader.SpriteCentre(s);
        return FormattableString.Invariant($"{s.Kind} of image {s.Image}, its part at {x:0}, {y:0}, {size}");
    }

    private static string Plain(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static IReadOnlyList<T> Replaced<T>(IReadOnlyList<T> list, int at, T with)
    {
        var copy = list.ToArray();
        copy[at] = with;
        return copy;
    }

    private static IReadOnlyList<T> Without<T>(IReadOnlyList<T> list, int at) => list.Where((_, i) => i != at).ToList();
}

/// <summary>What of a display's own capture is on its screen (pure).</summary>
internal static class CaptureScreen
{
    /// <summary>A hosted display's own screen (its background's size, <see cref="A350DrawLayout.NdScreen"/>); a gauge has no such bound.</summary>
    private static bool On(A350DrawCapture own, float x, float y) =>
        own.Gauge == CaptureTargets.UnitGauge ? x is > -10 and < 850 && y is > -10 and < 1034 : float.IsFinite(x) && float.IsFinite(y);

    public static bool Shows(A350DrawCapture own, DrawnText t) => !t.Clipped && On(own, t.X, t.Y);

    /// <summary>The letters of a text: the draw holds each text twice, as the text and as the triangles that paint it.</summary>
    public static bool IsGlyphs(A350DrawCapture own, DrawnShape s)
    {
        const float Reach = 12;   // a text's own point is its anchor, at an end or in the middle of its letters
        return s.Kind == "triangles" && s.Image != 0 && own.Texts.Any(t => t.X >= s.X0 - Reach && t.X <= s.X1 + Reach && t.Y >= s.Y0 - Reach && t.Y <= s.Y1 + Reach);
    }

    /// <summary>A shape that lies on the screen at least in part and is not clear.</summary>
    public static bool Shows(A350DrawCapture own, DrawnShape s) =>
        s.Colour is not { A: <= 0 } && float.IsFinite(s.X0) && float.IsFinite(s.Y0) && float.IsFinite(s.X1) && float.IsFinite(s.Y1)
        && (own.Gauge != CaptureTargets.UnitGauge || s.X1 > 0 && s.X0 < 840 && s.Y1 > 0 && s.Y0 < 1024);
}
