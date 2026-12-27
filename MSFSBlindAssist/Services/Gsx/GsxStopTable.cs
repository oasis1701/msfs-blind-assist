using System.Globalization;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// A stop table of a GSX profile (GSX 4.1.3, MSFS 2024): where each aircraft type stops, in metres from the stand's stop
/// position, without a <c>.py</c> function. A stand names its table (<c>stoptable = 2</c>), one table can serve many
/// stands ([DCK-49]):
/// <code>
/// [stop_table_2]
/// marks = [(-6.5, 0.0, 'label', ('318', '757/300', 'B38M')), ...]
/// unrecognised = 3.25
/// others = 3.5
/// </code>
/// </summary>
public sealed partial class GsxStopTable
{
    private readonly record struct Mark(string Type, GsxOffset Offset);

    /// <summary>A table that is named and missing, or whose text cannot be read: every offset is unknown.</summary>
    public static readonly GsxStopTable Unreadable = new([], null, null);

    private readonly IReadOnlyList<Mark> _marks;
    private readonly GsxOffset? _others, _unrecognised;

    private GsxStopTable(IReadOnlyList<Mark> marks, GsxOffset? others, GsxOffset? unrecognised)
        => (_marks, _others, _unrecognised) = (marks, others, unrecognised);

    /// <summary>
    /// The stop offset for this aircraft: the mark that names its ICAO type, else its model ("757/300"), else its family
    /// ("757"), else "others"; "unrecognised" for a type GSX has no number for. Null when it cannot be told ([DCK-48]).
    /// </summary>
    public GsxOffset? For(GsxAircraftId? ac)
    {
        if (ac == null) return _marks.Count == 0 && _others == _unrecognised ? _others : null;
        if (Find(ac.Icao) is { } own) return own;
        if (ac.IdMajor > 0)
        {
            if (Find(Model(ac.IdMajor, ac.IdMinor)) is { } model) return model;
            if (ac.AlternateIdMinor is { } minor && Find(Model(ac.IdMajor, minor)) is { } alternate) return alternate;
            if (Find(ac.IdMajor.ToString(CultureInfo.InvariantCulture)) is { } family) return family;
        }
        return ac.IdMajor > 0 ? _others : _unrecognised;
    }

    private static string Model(int major, int minor) => string.Create(CultureInfo.InvariantCulture, $"{major}/{minor}");

    private GsxOffset? Find(string type)
    {
        foreach (var mark in _marks)
            if (string.Equals(mark.Type, type, StringComparison.OrdinalIgnoreCase)) return mark.Offset;
        return null;
    }

    /// <summary>Reads the three values of a <c>[stop_table_n]</c> section; null for a line it does not have.</summary>
    public static GsxStopTable Parse(string? marks, string? others, string? unrecognised)
    {
        if (!TryMarks(marks ?? "[]", out var read)) return Unreadable;
        if (!TryRest(others ?? "default", out var rest) || !TryRest(unrecognised ?? others ?? "default", out var unknown)) return Unreadable;
        return new GsxStopTable(read, rest, unknown);
    }

    // "default": GSX's own stop, the same as at a stand without a stop function.
    private static bool TryRest(string text, out GsxOffset offset)
    {
        offset = GsxOffset.ByDoor;
        if (text.Trim().Equals("default", StringComparison.OrdinalIgnoreCase)) return true;
        if (!TryMetres(text, out double along)) return false;
        offset = new GsxOffset(along, 0);
        return true;
    }

    private static bool TryMetres(string text, out double metres)
        => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out metres) && double.IsFinite(metres);

    private static bool TryMarks(string text, out List<Mark> marks)
    {
        marks = [];
        text = text.Trim();
        if (!text.StartsWith('[') || !text.EndsWith(']') || text.Length < 2) return false;
        int at = 1, end = text.Length - 1;
        while (true)
        {
            while (at < end && char.IsWhiteSpace(text[at])) at++;
            if (at == end) return true;
            var match = MarkText().Match(text, at, end - at);
            if (!match.Success || match.Index != at) return false;
            if (!TryMetres(match.Groups["along"].Value, out double along) || !TryMetres(match.Groups["side"].Value, out double side)) return false;
            foreach (Match type in TypeText().Matches(match.Groups["types"].Value))
            {
                string name = type.Groups[1].Value.Trim();
                if (!KnownType().IsMatch(name)) return false; // a kind of type this reader does not know could be this very aircraft
                marks.Add(new Mark(name, new GsxOffset(along, side)));
            }
            at += match.Length;
        }
    }

    private const string Quoted = @"(?:'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*"")";

    // One mark and the comma behind it: (metres along, metres to the side, 'label', ('type', ...)).
    [GeneratedRegex(@"\G\(\s*(?<along>[-+.\deE]+)\s*,\s*(?<side>[-+.\deE]+)\s*,\s*" + Quoted
        + @"\s*,\s*[(\[]\s*(?<types>(?:" + Quoted + @"\s*(?:,\s*)?)*)[)\]]\s*(?:,\s*)?\)\s*(?:,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkText();

    [GeneratedRegex(@"['""]([^'""]*)['""]", RegexOptions.CultureInvariant)]
    private static partial Regex TypeText();

    // "320", "757/300", or an ICAO type: "B38M", "MD11".
    [GeneratedRegex(@"^(?:\d{1,4}(?:/\d{1,4})?|[A-Za-z][A-Za-z0-9]{1,4})$", RegexOptions.CultureInvariant)]
    private static partial Regex KnownType();
}
