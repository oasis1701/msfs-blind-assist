using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>What a capture shows, with everything that only moves or counts left out (pure).</summary>
/// <param name="Words">Texts with a word in them, their numbers as "#", with their color: their whole set is a state of the display.</param>
/// <param name="Marks">Bare numbers, single letters, map idents, shapes, frames and controls by what they are and roughly where: too
/// many come and go in flight for their set to be a state, so only one never seen before counts.</param>
internal sealed record CaptureMarks(IReadOnlySet<string> Words, IReadOnlySet<string> Marks)
{
    private static readonly Regex Number = new(@"[+-]?\d+(?:[.,:]\d+)*", RegexOptions.Compiled);
    private static readonly Regex Ident = new(@"^[A-Z0-9/]{2,7}$", RegexOptions.Compiled);

    /// <summary>How coarsely a colored mark's place counts: enough to tell a strip under the speed index from one above it.</summary>
    private const float PlaceX = 160, PlaceY = 340;

    public static CaptureMarks Of(A350DrawCapture capture)
    {
        var words = new SortedSet<string>(StringComparer.Ordinal);
        var marks = new SortedSet<string>(StringComparer.Ordinal);
        if (capture.Gauge != CaptureTargets.UnitGauge) Add(capture.Gauge, capture, words, marks);
        else
        {
            var split = A350UnitSplit.Split(capture);
            for (int n = 0; n < split.Count; n++)
                if (split[n].Display.Class != "BLANK")
                    Add((split[n].Display.Class == "FMGS" ? "MFD" : split[n].Display.Class) + (n == 0 ? " left" : " right"), split[n].Own, words, marks);
            foreach (var t in capture.Texts.Where(t => t.Display == 0 && !string.IsNullOrWhiteSpace(t.Text)))
                words.Add($"unit: \"{Number.Replace(t.Text.Trim(), "#")}\" {t.ColourName}");
        }
        return new CaptureMarks(words, marks);
    }

    private static void Add(string display, A350DrawCapture own, SortedSet<string> words, SortedSet<string> marks)
    {
        bool map = display.StartsWith("ND ", StringComparison.Ordinal);
        foreach (var t in own.Texts)
        {
            string text = t.Text.Trim();
            if (text.Length == 0 || !CaptureScreen.Shows(own, t)) continue;
            string shape = Number.Replace(text, "#");
            // The map's waypoints and airports come and go all flight: an ident counts by its color alone.
            if (map && Ident.IsMatch(text)) marks.Add($"{display}: a short name in {t.ColourName}");
            else if (shape.Count(char.IsLetter) > 1) words.Add($"{display}: \"{shape}\" {t.ColourName}");
            else if (shape.Any(char.IsLetter)) marks.Add($"{display}: \"{shape}\" {t.ColourName}");
            else if (text.Any(char.IsDigit))   // a speed bug's "1" is no "142": how many digits is what it is
                marks.Add(string.Create(CultureInfo.InvariantCulture, $"{display}: a number of {text.Count(char.IsDigit)} digits in {t.ColourName}{(map ? "" : Place(t.ColourName, t.X, 0))}"));
        }
        foreach (var s in own.Shapes ?? Array.Empty<DrawnShape>())
        {
            if (!CaptureScreen.Shows(own, s) || CaptureScreen.IsGlyphs(own, s)) continue;
            string colour = A350Rgba.NameOf(s.Colour);
            if (s.Image != 0)
            {
                var (x, y) = A350ShapeReader.SpriteCentre(s);
                marks.Add(string.Create(CultureInfo.InvariantCulture, $"{display}: image {s.Image}{Sprite}{Step(x, 32)},{Step(y, 32)}"));
            }
            else marks.Add($"{display}: {s.Kind} {colour}{(map ? "" : Place(colour, (s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2))}");
        }
        foreach (var f in own.Frames) marks.Add($"{display}: {(f.Wide ? "wide frame" : "frame")} {A350Rgba.NameOf(f.Colour)}");
        foreach (var e in own.Elements.Where(e => e.RectW > 0 && e.RectH > 0)) marks.Add($"{display}: control {e.Class}");
    }

    /// <summary>Between an image's number and the part of it drawn.</summary>
    public const string Sprite = " part ";

    private static string Place(string colour, float x, float y) => colour is "white" or "grey" or "black" ? ""
        : string.Create(CultureInfo.InvariantCulture, $" in area {Step(x, PlaceX)},{Step(y, PlaceY)}");

    private static int Step(float v, float size) => float.IsFinite(v) ? (int)Math.Clamp(Math.Floor(v / size), -99, 99) : -99;
}

/// <summary>How much a watch may write.</summary>
internal sealed record WatchLimits(int Files = 400, int PerSource = 60, long Bytes = 200L * 1024 * 1024);

/// <summary>
/// Decides which captures of a watch are worth a file (pure; the caller writes and tells <see cref="Wrote"/>): one whose words make a
/// state not written before, or that holds a mark never seen before. So a TCAS advisory of three seconds is kept, and a tape that rolls
/// or a clock that counts is not. A source that has used its share writes only for something red or amber it never showed.
/// </summary>
internal sealed class CaptureWatch(WatchLimits limits)
{
    /// <summary>An image that shows this many parts of itself scrolls: further parts are no news.</summary>
    public const int PartsPerImage = 24;

    private sealed class Source
    {
        public readonly HashSet<string> States = new(StringComparer.Ordinal), Marks = new(StringComparer.Ordinal), WordsSeen = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Parts = new(StringComparer.Ordinal);
        public IReadOnlySet<string>? Last;
        public int Files;
    }

    private readonly Dictionary<string, Source> _sources = new(StringComparer.Ordinal);

    public int Files { get; private set; }
    public long Bytes { get; private set; }

    /// <summary>Changes that were news and not written, for the limits.</summary>
    public int Withheld { get; private set; }

    /// <summary>The whole watch has used what it may: nothing more is written.</summary>
    public bool Full => Files >= limits.Files || Bytes >= limits.Bytes;

    /// <summary>What is new on <paramref name="source"/>, in words for the index, or null when there is nothing to write.</summary>
    public string? News(string source, CaptureMarks now)
    {
        if (!_sources.TryGetValue(source, out var s)) _sources[source] = s = new Source();
        bool first = s.Last is null;
        var before = s.Last ?? now.Words;
        s.Last = now.Words;

        bool newState = s.States.Add(string.Join("\n", now.Words));
        var newWords = now.Words.Where(s.WordsSeen.Add).ToList();
        var newMarks = now.Marks.Where(m => s.Marks.Add(m) && !Scrolls(s, m)).ToList();
        if (!first && !newState && newMarks.Count == 0) return null;

        bool alarming = newWords.Concat(newMarks).Any(m => m.Contains(" red", StringComparison.Ordinal) || m.Contains(" amber", StringComparison.Ordinal));
        if (Full || s.Files >= limits.PerSource && !alarming)
        {
            Withheld++;
            return null;
        }
        if (first) return "first look";
        var what = now.Words.Except(before).Select(w => "now " + w).Concat(before.Except(now.Words).Select(w => "gone " + w))
            .Concat(newMarks.Select(m => "new " + m)).ToList();
        const int Named = 12;
        return string.Join("; ", what.Take(Named)) + (what.Count > Named ? string.Create(CultureInfo.InvariantCulture, $"; and {what.Count - Named} more") : "");
    }

    private static bool Scrolls(Source s, string mark)
    {
        int at = mark.IndexOf(CaptureMarks.Sprite, StringComparison.Ordinal);
        if (at < 0 || !mark.Contains(": image ", StringComparison.Ordinal)) return false;
        return (s.Parts[mark[..at]] = s.Parts.GetValueOrDefault(mark[..at]) + 1) > PartsPerImage;
    }

    /// <summary>A file was written for <paramref name="source"/>.</summary>
    public void Wrote(string source, long bytes)
    {
        _sources[source].Files++;
        Files++;
        Bytes += bytes;
    }

    /// <summary>A line of the index: the time, the file and what changed, a tab between them.</summary>
    public static string IndexLine(DateTime utc, string file, string source, string what) =>
        string.Join('\t', utc.ToString("yyyy-MM-dd HH:mm:ss.f'Z'", CultureInfo.InvariantCulture), file, source, Flat(what));

    private static string Flat(string s) => string.Concat(s.Select(c => char.IsControl(c) ? ' ' : c));
}
