namespace MSFSBlindAssist.Services.SayIntentions;

/// <summary>How a leg of the imported taxi_route got its name.</summary>
public enum TaxiRouteLegSource { Exact, Alias, TrackFill, Unresolved }

/// <summary>One leg of the imported route. <paramref name="Name"/> is the scenery's spelling
/// (Exact, Alias, TrackFill) or the token itself (Unresolved). <paramref name="SayIntentionsName"/>
/// is the token; for a TrackFill leg, the token or tokens it stands in for, joined with ", ".</summary>
public readonly record struct TaxiRouteLeg(string Name, TaxiRouteLegSource Source, string SayIntentionsName)
{
    /// <summary>Why a leg that has a name is still not handed to the planner. A leg that is
    /// left out keeps its place in the list.</summary>
    public TaxiRouteLegOmission Omission { get; init; }
}

/// <summary>CrossedOnly: SayIntentions named the taxiway, and its ground track only crosses
/// it. SameTaxiwayAgain: the same leg going on, named once more: the repeat of the taxiway
/// before a CrossedOnly leg ("G, H1, G": the second G), or a taxiway named again directly
/// after itself, as SayIntentions does after each runway the taxiway crosses
/// ("N, RWY15R, N": the second N).</summary>
public enum TaxiRouteLegOmission { None, CrossedOnly, SameTaxiwayAgain }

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

    /// <param name="firstLegAhead">After a late press, the leg the route resumes at
    /// (<see cref="CutLegsBehind"/> on the legs before the fill); otherwise 0. The legs
    /// before it are behind the aircraft and are not looked for in the track.</param>
    public static IReadOnlyList<TaxiRouteLeg> FillFromTrack(
        IReadOnlyList<TaxiRouteLeg> legs, IReadOnlyList<string> trackLegs, int firstLegAhead = 0)
    {
        int n = legs.Count;
        var trackKeys = new string[trackLegs.Count];
        for (int t = 0; t < trackKeys.Length; t++)
            trackKeys[t] = SayIntentionsClearanceParser.NormalizeTaxiwayName(trackLegs[t]);

        // One forward cursor locates each resolved leg in the track. A taxiway named again
        // directly after itself is the same leg going on ([SITR-11]): it shares the track
        // leg of the mention before it, so a hole beside it still has both anchors.
        // A leg behind the aircraft takes no track leg: on a route that returns to its
        // taxiway ("A, B, A, X, C" pressed on B) it would take the track leg of the later
        // mention, and every anchor after it would be missed.
        var index = new int?[n];
        int cursor = 0;
        string? previousKey = null;
        for (int i = firstLegAhead; i < n; i++)
        {
            if (legs[i].Source == TaxiRouteLegSource.Unresolved) { previousKey = null; continue; }
            string key = SayIntentionsClearanceParser.NormalizeTaxiwayName(legs[i].Name);
            if (key == previousKey) { index[i] = index[i - 1]; continue; }
            previousKey = key;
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

    /// <summary>Marks a taxiway SayIntentions named between two mentions of another one
    /// ("G, H1, G") as left out, together with the second mention, when the track only
    /// crosses it. Both must hold, each read from how many names the list and the track
    /// share in order (<see cref="CommonSubsequenceLength"/>), never from one alignment of
    /// the two: (1) the list agrees with the track as well without "H1, G", so the track
    /// needs neither a leg on H1 nor a return to G; (2) it agrees less well without the
    /// whole stretch on G (<see cref="StretchAround"/>), so the track does drive G here. A
    /// bypass the track drives stays ("A, C, A" against "A, C, A"), and so does a pair the
    /// track gives no reading of (it drives neither taxiway, or it leaves the taxiway and
    /// returns by another name). Legs keep their place; only
    /// <see cref="TaxiRouteLeg.Omission"/> changes.</summary>
    public static IReadOnlyList<TaxiRouteLeg> MarkCrossedTaxiways(
        IReadOnlyList<TaxiRouteLeg> legs, IReadOnlyList<string> trackLegs)
    {
        int n = legs.Count;
        string?[] keys = KeysOf(legs);
        if (!HasTaxiwayNamedAround(keys) || trackLegs.Count == 0) return legs;

        var trackKeys = new string[trackLegs.Count];
        for (int t = 0; t < trackKeys.Length; t++)
            trackKeys[t] = SayIntentionsClearanceParser.NormalizeTaxiwayName(trackLegs[t]);

        // The legs that still count toward agreement with the track. A leg that is left
        // out stops counting, which by test (1) leaves the agreement where it was.
        var counted = (string?[])keys.Clone();
        int agreement = CommonSubsequenceLength(counted, 0, trackKeys);

        // Test (1) for leg m, named between two mentions of one taxiway. A name the scenery
        // lacks is never a crossing, and a leg the track itself supplied is driven.
        bool TrackNeedsNoLegOn(int m) =>
            keys[m] != null && legs[m].Source != TaxiRouteLegSource.TrackFill
            && AgreementWithout(counted, m, m + 1, trackKeys) == agreement;

        TaxiRouteLeg[]? marked = null;
        for (int i = 1; i + 1 < n; i++)
        {
            string? around = keys[i - 1];
            if (around == null || keys[i] == around || keys[i + 1] != around) continue;
            if (!TrackNeedsNoLegOn(i)) continue;

            var (first, last) = StretchAround(keys, i, TrackNeedsNoLegOn);
            if (AgreementWithout(counted, first, last, trackKeys) == agreement) continue;

            marked ??= legs.ToArray();
            marked[i] = marked[i] with { Omission = TaxiRouteLegOmission.CrossedOnly };
            marked[i + 1] = marked[i + 1] with { Omission = TaxiRouteLegOmission.SameTaxiwayAgain };
            counted[i] = null;
            counted[i + 1] = null;
            i++; // the repeat is the same leg going on: next comes the name after it
        }
        return marked ?? legs;
    }

    /// <summary>How many names the list shares with the track, in order, when legs
    /// <paramref name="first"/> to <paramref name="last"/> do not count.</summary>
    private static int AgreementWithout(string?[] counted, int first, int last, string[] trackKeys)
    {
        var without = (string?[])counted.Clone();
        for (int k = first; k <= last; k++) without[k] = null;
        return CommonSubsequenceLength(without, 0, trackKeys);
    }

    /// <summary>The stretch of the list that stays on the taxiway named on both sides of
    /// leg <paramref name="middle"/>: its mentions that follow one another directly, or
    /// with one name between that passes <paramref name="trackNeedsNoLegOn"/>
    /// ("G, G, H1, G, H, G"). Test (2) of <see cref="MarkCrossedTaxiways"/> asks about the
    /// whole stretch, because the track has ONE leg for it, whichever mention that leg is
    /// counted against. A name the track drives ends the stretch: the mention beyond it is
    /// another piece of that taxiway, and a track leg there says nothing about this one.</summary>
    private static (int First, int Last) StretchAround(
        string?[] keys, int middle, Func<int, bool> trackNeedsNoLegOn)
    {
        string? around = keys[middle - 1];
        int first = middle - 1, last = middle + 1;
        while (true)
        {
            if (first >= 1 && keys[first - 1] == around) first--;
            else if (first >= 2 && keys[first - 2] == around && trackNeedsNoLegOn(first - 1)) first -= 2;
            else break;
        }
        while (true)
        {
            if (last + 1 < keys.Length && keys[last + 1] == around) last++;
            else if (last + 2 < keys.Length && keys[last + 2] == around && trackNeedsNoLegOn(last + 1)) last += 2;
            else break;
        }
        return (first, last);
    }

    private static string?[] KeysOf(IReadOnlyList<TaxiRouteLeg> legs)
    {
        var keys = new string?[legs.Count];
        for (int i = 0; i < keys.Length; i++)
            keys[i] = legs[i].Source == TaxiRouteLegSource.Unresolved
                ? null : SayIntentionsClearanceParser.NormalizeTaxiwayName(legs[i].Name);
        return keys;
    }

    /// <summary>True when the list names a taxiway directly between two mentions of another
    /// one: the only shape <see cref="MarkCrossedTaxiways"/> can mark.</summary>
    private static bool HasTaxiwayNamedAround(string?[] legKeys)
    {
        for (int i = 1; i + 1 < legKeys.Length; i++)
            if (legKeys[i] != null && legKeys[i - 1] != null
                && legKeys[i - 1] == legKeys[i + 1] && legKeys[i] != legKeys[i - 1])
                return true;
        return false;
    }

    /// <summary>Marks a taxiway named again directly after itself as the same leg going on,
    /// so it reaches the planner once ([SITR-11]). SayIntentions names a taxiway again after
    /// each runway it crosses ("N, RWY15R, N, RWY15L, N"), and the runway tokens in the
    /// middle are dropped ([SITR-1]), which leaves the name several times in a row. "Directly
    /// after" is read among the legs that are seated: a name the scenery lacks or a leg
    /// already left out in between ("T, X, T" with X unresolved) does not make the second
    /// mention a leg of its own, since nothing would be seated between the two. Needs no
    /// track. Legs keep their place; only <see cref="TaxiRouteLeg.Omission"/> changes.</summary>
    public static IReadOnlyList<TaxiRouteLeg> MarkTaxiwaysNamedAgain(IReadOnlyList<TaxiRouteLeg> legs)
    {
        TaxiRouteLeg[]? marked = null;
        string? lastSeated = null;
        for (int i = 0; i < legs.Count; i++)
        {
            TaxiRouteLeg leg = legs[i];
            if (leg.Source == TaxiRouteLegSource.Unresolved || leg.Omission != TaxiRouteLegOmission.None)
                continue;

            string key = SayIntentionsClearanceParser.NormalizeTaxiwayName(leg.Name);
            if (key == lastSeated)
            {
                marked ??= legs.ToArray();
                marked[i] = leg with { Omission = TaxiRouteLegOmission.SameTaxiwayAgain };
            }
            else
            {
                lastSeated = key;
            }
        }
        return marked ?? legs;
    }

    /// <summary>Resolve, then fill the holes, then cut what is behind, then leave out what the
    /// track only crosses, then what is named again directly after itself. The snap runs at
    /// most once, and only when a hole, a cut or a taxiway named around another needs the
    /// track.</summary>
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
        if (trackPosition != TrackPosition.NoTrack
            && (hasHole || trackPosition == TrackPosition.Along || HasTaxiwayNamedAround(KeysOf(legs))))
            snap = snapTrackAhead();

        if (snap != null && hasHole)
        {
            int firstLegAhead = trackPosition == TrackPosition.Along
                ? CutLegsBehind(legs, snap.Taxiways).Behind.Count
                : 0;
            legs = FillFromTrack(legs, snap.Taxiways, firstLegAhead);
        }

        IReadOnlyList<TaxiRouteLeg> behind = Array.Empty<TaxiRouteLeg>();
        if (snap != null && trackPosition == TrackPosition.Along)
            (legs, behind) = CutLegsBehind(legs, snap.Taxiways);

        // At any track position: SayIntentions writes the route and the track together, so
        // the whole track is the route's own path even when the aircraft is not yet on it.
        if (snap != null)
            legs = MarkCrossedTaxiways(legs, snap.Taxiways);

        // Last, and with or without a track: what the steps above left out decides which
        // mentions now follow one another.
        legs = MarkTaxiwaysNamedAgain(legs);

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
    /// <summary>Names of the legs ahead that go to the planner: not Unresolved, not left out.</summary>
    public IReadOnlyList<string> Taxiways =>
        Legs.Where(l => l.Source != TaxiRouteLegSource.Unresolved && l.Omission == TaxiRouteLegOmission.None)
            .Select(l => l.Name).ToList();

    /// <summary>Names of the legs ahead that are Unresolved.</summary>
    public IReadOnlyList<string> Unresolved =>
        Legs.Where(l => l.Source == TaxiRouteLegSource.Unresolved).Select(l => l.Name).ToList();

    /// <summary>SayIntentions' names of the legs ahead that its track only crosses.</summary>
    public IReadOnlyList<string> Crossed =>
        Legs.Where(l => l.Omission == TaxiRouteLegOmission.CrossedOnly).Select(l => l.SayIntentionsName).ToList();

    /// <summary>Names of the legs ahead that are not Unresolved, the left-out ones included:
    /// the list the controller's words are matched against.</summary>
    public IReadOnlyList<string> NamedTaxiways =>
        Legs.Where(l => l.Source != TaxiRouteLegSource.Unresolved).Select(l => l.Name).ToList();

    /// <summary>For each entry of <see cref="NamedTaxiways"/>, its index in
    /// <see cref="Taxiways"/>; for a left-out leg, that of the taxiway it was left out of.</summary>
    public IReadOnlyList<int> SeatedIndexOfNamed
    {
        get
        {
            var indexes = new List<int>(Legs.Count);
            int seated = -1;
            foreach (TaxiRouteLeg leg in Legs)
            {
                if (leg.Source == TaxiRouteLegSource.Unresolved) continue;
                if (leg.Omission == TaxiRouteLegOmission.None) seated++;
                indexes.Add(seated);
            }
            return indexes;
        }
    }
}
