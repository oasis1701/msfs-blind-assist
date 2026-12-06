using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Database;

/// <summary>
/// What the pilot typed into the "Update these airports" box, checked before anything runs.
/// Pure: <c>AirportUpdateRequestTests</c>.
/// </summary>
public sealed record AirportUpdateRequest(IReadOnlyList<string> Idents, string? Error)
{
    /// <summary>More than this many is a job for a full rebuild, not a quick update.</summary>
    public const int MaxAirports = 25;

    // An airport ident in the navdatareader database: letters and digits only, 2 to 5 long
    // (ICAO "EGLL", FAA-style "1G4", a few 5-character MSFS idents). Anything else is refused
    // rather than passed on — above all the filter's own glob characters, because "*" or "EG*"
    // in IncludeAirportIcaoFilter would quietly turn a quick update into a whole-region one.
    private static readonly Regex IdentShape = new("^[A-Z0-9]{2,5}$", RegexOptions.CultureInvariant);

    public bool IsValid => Error == null && Idents.Count > 0;

    /// <summary>Splits on spaces, commas and semicolons, upper-cases, drops repeats.</summary>
    public static AirportUpdateRequest Parse(string? text)
    {
        var tokens = (text ?? "")
            .Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim().ToUpperInvariant())
            .Where(t => t.Length > 0)
            .ToList();

        if (tokens.Count == 0)
            return new AirportUpdateRequest(Array.Empty<string>(), "Type at least one airport code, for example EGLL.");

        var bad = tokens.Where(t => !IdentShape.IsMatch(t)).Distinct().ToList();
        if (bad.Count > 0)
            return new AirportUpdateRequest(Array.Empty<string>(),
                $"Not an airport code: {string.Join(", ", bad)}. Use letters and digits only, for example EGLL or KJFK.");

        var idents = tokens.Distinct().ToList();
        if (idents.Count > MaxAirports)
            return new AirportUpdateRequest(Array.Empty<string>(),
                $"That is {idents.Count} airports. Update at most {MaxAirports} at a time, or rebuild the whole database.");

        return new AirportUpdateRequest(idents, null);
    }
}
