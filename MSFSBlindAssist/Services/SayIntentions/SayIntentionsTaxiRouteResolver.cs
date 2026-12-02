namespace MSFSBlindAssist.Services.SayIntentions;

/// <summary>How a leg of the imported taxi_route got its name.</summary>
public enum TaxiRouteLegSource { Exact, Alias, TrackFill, Unresolved }

/// <summary>One leg of the imported route. <paramref name="Name"/> is the scenery's spelling
/// (Exact, Alias, TrackFill) or the token itself (Unresolved). <paramref name="SayIntentionsName"/>
/// is the token; for a TrackFill leg, the token or tokens it stands in for, joined with ", ".</summary>
public readonly record struct TaxiRouteLeg(string Name, TaxiRouteLegSource Source, string SayIntentionsName);

/// <summary>Matches the taxiway names of flight.json's taxi_route against the scenery's own
/// names, and fills names the scenery lacks from the ground track.</summary>
public static class SayIntentionsTaxiRouteResolver
{
    public static IReadOnlyList<TaxiRouteLeg> ResolveNames(
        IReadOnlyList<string> taxiways,
        IReadOnlyCollection<string> realTaxiwayNames,
        Func<string, string> resolveAlias)
    {
        // Normalized form -> the real name to use: an ordinally equal one is picked per token
        // below; otherwise the ordinally smallest.
        var byNormalized = new Dictionary<string, string>(StringComparer.Ordinal);
        var realSet = new HashSet<string>(realTaxiwayNames, StringComparer.Ordinal);
        foreach (string real in realTaxiwayNames)
        {
            string key = SayIntentionsClearanceParser.NormalizeTaxiwayName(real);
            if (!byNormalized.TryGetValue(key, out string? best) || string.CompareOrdinal(real, best) < 0)
                byNormalized[key] = real;
        }

        var legs = new List<TaxiRouteLeg>(taxiways.Count);
        foreach (string token in taxiways)
        {
            string key = SayIntentionsClearanceParser.NormalizeTaxiwayName(token);
            if (realSet.Contains(token))
            {
                legs.Add(new TaxiRouteLeg(token, TaxiRouteLegSource.Exact, token));
            }
            else if (byNormalized.TryGetValue(key, out string? exact))
            {
                legs.Add(new TaxiRouteLeg(exact, TaxiRouteLegSource.Exact, token));
            }
            else
            {
                string alias = resolveAlias(token);
                if (!string.Equals(alias, token, StringComparison.Ordinal) && realSet.Contains(alias))
                    legs.Add(new TaxiRouteLeg(alias, TaxiRouteLegSource.Alias, token));
                else
                    legs.Add(new TaxiRouteLeg(token, TaxiRouteLegSource.Unresolved, token));
            }
        }
        return legs;
    }

    public static IReadOnlyList<TaxiRouteLeg> FillFromTrack(
        IReadOnlyList<TaxiRouteLeg> legs, IReadOnlyList<string> trackLegs)
    {
        int n = legs.Count;
        var trackKeys = new string[trackLegs.Count];
        for (int t = 0; t < trackKeys.Length; t++)
            trackKeys[t] = SayIntentionsClearanceParser.NormalizeTaxiwayName(trackLegs[t]);

        // One forward cursor locates each resolved leg in the track.
        var index = new int?[n];
        int cursor = 0;
        for (int i = 0; i < n; i++)
        {
            if (legs[i].Source == TaxiRouteLegSource.Unresolved) continue;
            string key = SayIntentionsClearanceParser.NormalizeTaxiwayName(legs[i].Name);
            for (int t = cursor; t < trackKeys.Length; t++)
            {
                if (trackKeys[t] != key) continue;
                index[i] = t;
                cursor = t + 1;
                break;
            }
        }

        var result = new List<TaxiRouteLeg>(n);
        int pos = 0;
        while (pos < n)
        {
            if (legs[pos].Source != TaxiRouteLegSource.Unresolved)
            {
                result.Add(legs[pos]);
                pos++;
                continue;
            }

            int end = pos;
            while (end + 1 < n && legs[end + 1].Source == TaxiRouteLegSource.Unresolved) end++;
            int runLength = end - pos + 1;

            int? left = pos == 0 ? -1 : index[pos - 1];
            int? right = end == n - 1 ? trackLegs.Count : index[end + 1];

            bool filled = false;
            if (left.HasValue && right.HasValue)
            {
                int fillLength = right.Value - left.Value - 1;
                if (fillLength > 0 && SayIntentionsTaxiPathSnapper.IsShortEnoughToDescribe(runLength, fillLength))
                {
                    var tokens = new List<string>(runLength);
                    for (int k = pos; k <= end; k++) tokens.Add(legs[k].SayIntentionsName);
                    string joined = string.Join(", ", tokens);
                    for (int t = left.Value + 1; t < right.Value; t++)
                        result.Add(new TaxiRouteLeg(trackLegs[t], TaxiRouteLegSource.TrackFill, joined));
                    filled = true;
                }
            }
            if (!filled)
                for (int k = pos; k <= end; k++) result.Add(legs[k]);

            pos = end + 1;
        }
        return result;
    }
}
