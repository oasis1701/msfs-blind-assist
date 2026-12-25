using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Services.SayIntentions;

public enum TaxiRouteTokenKind { Taxiway, Runway }

/// Text: a taxiway name as SayIntentions wrote it, trimmed; or a runway designator after CleanRunway ("24", "07L").
public readonly record struct TaxiRouteToken(TaxiRouteTokenKind Kind, string Text);

public sealed record ParsedTaxiRoute(
    IReadOnlyList<TaxiRouteToken> Tokens,
    IReadOnlyList<string> Taxiways,
    string? LeadingRunway,
    string? DestinationRunway,
    IReadOnlyList<string> MiddleRunways)
{
    public bool HasTaxiways => Taxiways.Count > 0;
}

/// <summary>
/// Reads the comma-separated <c>taxi_route</c> string of SayIntentions' flight.json
/// ("RWY24, E7, T, G1"). See [SITR-1].
/// </summary>
public static class SayIntentionsTaxiRouteParser
{
    private static readonly Regex RunwayToken = new(
        @"^RWY[\s-]*(\d{1,2}\s?[LCR]?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static ParsedTaxiRoute Parse(string? taxiRoute)
    {
        var tokens = new List<TaxiRouteToken>();
        if (!string.IsNullOrWhiteSpace(taxiRoute))
        {
            foreach (string raw in taxiRoute.Split(','))
            {
                string piece = raw.Trim();
                if (piece.Length == 0) continue;

                Match m = RunwayToken.Match(piece);
                string? runway = m.Success ? SayIntentionsClearanceParser.CleanRunway(m.Groups[1].Value) : null;
                tokens.Add(runway != null
                    ? new TaxiRouteToken(TaxiRouteTokenKind.Runway, runway)
                    : new TaxiRouteToken(TaxiRouteTokenKind.Taxiway, piece));
            }
        }

        var taxiways = new List<string>();
        var middle = new List<string>();
        string? leading = null;
        string? destination = null;
        for (int i = 0; i < tokens.Count; i++)
        {
            TaxiRouteToken t = tokens[i];
            if (t.Kind == TaxiRouteTokenKind.Taxiway) taxiways.Add(t.Text);
            else if (i == 0) leading = t.Text;
            else if (i == tokens.Count - 1) destination = t.Text;
            else middle.Add(t.Text);
        }

        return new ParsedTaxiRoute(tokens, taxiways, leading, destination, middle);
    }
}
