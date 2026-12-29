using System;
using System.Collections.Generic;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Faults that are a severity, a percentage that climbs, rather than a state (DA40-10). A
/// number does not speak on the ordinary path (DA40-9), so the onset is announced here, and a
/// material worsening after it. Not the value: announcing every percent would bury the one
/// that mattered. Nothing is said when it returns to zero.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>How much worse it has to get before it is worth saying again.</summary>
    private const double GradedFailureStep = 25;

    /// <summary>
    /// Key to what it is called and the factor that turns its RAW value into a percentage: 1
    /// for a value that builds to 100, 100 for one that runs 0 to 1. The onset and worsening
    /// tests are in percent.
    /// </summary>
    private static readonly Dictionary<string, (string What, double ToPercent)> GradedFailures = new(StringComparer.Ordinal)
    {
        // Never the coolant leak, turbocharger or boost leak failures: the model reads all
        // three as on/off (Failures.cs), so they are ordinary failure flags.
        // The DA40 is not approved for flight into known icing, and its induction filter
        // blocks with ice unless alternate air is open.
        ["DA40_ICE_FILTER"] = ("Induction filter icing", 1)
    };

    /// <summary>Exposed for the tests, which check every one exists and is polled.</summary>
    public static IReadOnlyCollection<string> GradedFailureKeys => GradedFailures.Keys;

    private readonly Dictionary<string, double> _gradedSpoken = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns true for a graded failure, which keeps it off the generic path — the generic
    /// announcer would either say nothing (it is a number) or say everything (every percent).
    /// </summary>
    private bool NoteGradedFailure(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        if (!GradedFailures.TryGetValue(varKey, out var graded)) return false;

        double pct = value * graded.ToPercent;
        double? last = _gradedSpoken.TryGetValue(varKey, out double l) ? l : null;
        string? call = GradedFailureCall(graded.What, last, pct, out bool record);
        if (record) _gradedSpoken[varKey] = pct;

        if (call != null && !Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet.Contains(varKey))
            announcer.AnnounceImmediate(call);
        return true;
    }

    /// <summary>
    /// What one reading of a graded failure says, in PERCENT. A first reading is a baseline,
    /// never an onset (connecting to an aeroplane that already has the fault must not announce
    /// it as new); a return to zero is recorded silently; otherwise the onset, and every 25
    /// points worse.
    /// </summary>
    internal static string? GradedFailureCall(string what, double? lastPct, double pct, out bool record)
    {
        record = true;
        if (lastPct is null || pct < 0.5) return null;

        bool onset = lastPct.Value < 0.5;
        bool worse = pct >= lastPct.Value + GradedFailureStep;
        if (!onset && !worse) { record = false; return null; }

        return onset ? $"{what}, {pct:0} percent" : $"{what} worsening, {pct:0} percent";
    }
}
