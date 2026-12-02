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
            if (key.Length == 0)
            {
                // No letter or digit ("-"): nothing to match, whatever the real names hold.
                legs.Add(new TaxiRouteLeg(token, TaxiRouteLegSource.Unresolved, token));
            }
            else if (realSet.Contains(token))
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

    /// <summary>Splits off the legs the aircraft has already passed. The route resumes at the
    /// leg whose remaining legs agree most with the track still ahead (longest common
    /// subsequence); on a tie the later leg, since a late press means more is behind. No cut
    /// is made when it would agree less with the track ahead than all the legs do: a spur
    /// that names a later leg first ("A, B, C" against "C, A, B, C") would lose A and B.</summary>
    public static (IReadOnlyList<TaxiRouteLeg> Ahead, IReadOnlyList<TaxiRouteLeg> Behind) CutLegsBehind(
        IReadOnlyList<TaxiRouteLeg> legs, IReadOnlyList<string> trackLegsAhead)
    {
        int n = legs.Count;
        var legKeys = new string?[n];
        for (int i = 0; i < n; i++)
            legKeys[i] = legs[i].Source == TaxiRouteLegSource.Unresolved
                ? null : SayIntentionsClearanceParser.NormalizeTaxiwayName(legs[i].Name);
        var trackKeys = new string[trackLegsAhead.Count];
        for (int t = 0; t < trackKeys.Length; t++)
            trackKeys[t] = SayIntentionsClearanceParser.NormalizeTaxiwayName(trackLegsAhead[t]);

        string? first = null;
        foreach (string key in trackKeys)
        {
            if (Array.IndexOf(legKeys, key) < 0) continue;
            first = key;
            break;
        }
        if (first == null) return (legs, Array.Empty<TaxiRouteLeg>());

        int bestIndex = -1, bestScore = -1;
        for (int i = 0; i < n; i++)
        {
            if (legKeys[i] != first) continue;
            int score = CommonSubsequenceLength(legKeys, i, trackKeys);
            if (score >= bestScore) { bestScore = score; bestIndex = i; }
        }
        if (bestScore < CommonSubsequenceLength(legKeys, 0, trackKeys))
            return (legs, Array.Empty<TaxiRouteLeg>());
        return (legs.Skip(bestIndex).ToList(), legs.Take(bestIndex).ToList());
    }

    private static int CommonSubsequenceLength(string?[] legKeys, int from, string[] trackKeys)
    {
        var row = new int[trackKeys.Length + 1];
        for (int i = legKeys.Length - 1; i >= from; i--)
        {
            int diagonal = 0; // row[t + 1] of the previous leg, before it is overwritten
            for (int t = trackKeys.Length - 1; t >= 0; t--)
            {
                int below = row[t];
                row[t] = legKeys[i] != null && legKeys[i] == trackKeys[t]
                    ? diagonal + 1
                    : Math.Max(row[t], row[t + 1]);
                diagonal = below;
            }
        }
        return row[0];
    }

    /// <summary>Resolve, then fill the holes, then cut what is behind. The snap runs at most
    /// once, and only when a hole or a cut needs the track.</summary>
    public static TaxiRoutePlan ResolveTaxiRoute(
        ParsedTaxiRoute route,
        IReadOnlyCollection<string> realTaxiwayNames,
        Func<string, string> resolveAlias,
        TrackPosition trackPosition,
        Func<SnapResult> snapTrackAhead)
    {
        IReadOnlyList<TaxiRouteLeg> legs = ResolveNames(route.Taxiways, realTaxiwayNames, resolveAlias);
        bool hasHole = legs.Any(l => l.Source == TaxiRouteLegSource.Unresolved);

        SnapResult? snap = null;
        if (trackPosition != TrackPosition.NoTrack && (hasHole || trackPosition == TrackPosition.Along))
            snap = snapTrackAhead();

        if (snap != null && hasHole)
            legs = FillFromTrack(legs, snap.Taxiways);

        IReadOnlyList<TaxiRouteLeg> behind = Array.Empty<TaxiRouteLeg>();
        if (snap != null && trackPosition == TrackPosition.Along)
            (legs, behind) = CutLegsBehind(legs, snap.Taxiways);

        return new TaxiRoutePlan(legs, behind, trackPosition, snap);
    }
}

/// <summary>The imported route: <paramref name="Legs"/> ahead of the aircraft, every source, in
/// order; <paramref name="Behind"/> cut off and never spoken; the track position and the snap
/// (null when none ran).</summary>
public sealed record TaxiRoutePlan(
    IReadOnlyList<TaxiRouteLeg> Legs,
    IReadOnlyList<TaxiRouteLeg> Behind,
    TrackPosition TrackPosition,
    SnapResult? Snap)
{
    /// <summary>Names of the legs ahead that are not Unresolved.</summary>
    public IReadOnlyList<string> Taxiways =>
        Legs.Where(l => l.Source != TaxiRouteLegSource.Unresolved).Select(l => l.Name).ToList();

    /// <summary>Names of the legs ahead that are Unresolved.</summary>
    public IReadOnlyList<string> Unresolved =>
        Legs.Where(l => l.Source == TaxiRouteLegSource.Unresolved).Select(l => l.Name).ToList();
}
