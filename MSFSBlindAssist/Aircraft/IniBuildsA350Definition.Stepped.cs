using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The ND mode and range knobs (2.0.0 encoders, <see cref="A350SteppedSelector"/>): a pick of a position steps the knob there with its
/// own increase and decrease events, one knob to a calculator string, and is read again on the state variable's next update until it
/// shows the position or <see cref="A350SteppedSelector.MaxSteps"/> steps are spent. The screen reader says the pick; the knob's way
/// there is never spoken, and a position reached other than the picked one is said once.
/// </summary>
public partial class IniBuildsA350Definition
{
    /// <summary>How long after a run its row's deliveries stay unspoken: the stream follows the aircraft by a batch period.</summary>
    internal const int SteppedEchoMs = 1500;

    /// <summary>Each stepped row's time until which its deliveries are the run's own: <see cref="long.MaxValue"/> while a run goes.</summary>
    private readonly Dictionary<string, long> _steppedQuietUntil = new(StringComparer.Ordinal);

    /// <summary>Whether a stepped row's delivery is its run's (the pick's way there, or its echo): consumed, never spoken.</summary>
    private bool IsSteppedQuiet(string key) => _steppedQuietUntil.TryGetValue(key, out long until) && Clock() <= until;

    /// <summary>The target of each stepped row's run in flight (removed when that run ends).</summary>
    private readonly Dictionary<string, int> _steppedInFlight = new(StringComparer.Ordinal);

    /// <summary>A panel pick of a stepped row: refused aloud before any step, or run in the background.</summary>
    private A350WriteOutcome HandleStepped(A350PlacedRow row, A350SteppedKnob knob, double value, SimConnectManager sim,
        ScreenReaderAnnouncer announcer)
    {
        int target = (int)Math.Round(value);
        // The same pick again while its run goes (the ND window re-presses until the knob shows it): the run is the answer. It starts
        // nothing and sends nothing, and reports Sent as the first pick did; another target supersedes the run as ever.
        if (_steppedInFlight.TryGetValue(row.Key, out int running) && running == target)
            return A350WriteOutcome.Sent;
        if (SteppedRefusal(row, knob, target, sim, SaidName(row.Key, row.Name)) is { } refusal)
        {
            announcer.Announce(refusal);
            ReRead(row.Key, sim);
            return A350WriteOutcome.Refused;
        }
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            ReRead(row.Key, sim);
            return A350WriteOutcome.Unavailable;
        }
        _ = RunSteppedAsync(row, knob, target, sim, announcer, speak: true);
        return A350WriteOutcome.Sent;
    }

    private string? SteppedRefusal(A350PlacedRow row, A350SteppedKnob knob, int target, SimConnectManager sim, string name) =>
        A350SteppedSelector.Refusal(knob, name, target, Cached(sim, KeyForInput(knob.AvailableVar)), Cached(sim, KeyForInput(A350SteppedSelector.FmsSourceVar)));

    /// <summary>The First Officer's pick of a stepped row: true only when a later read shows the position; nothing is said (the flow's
    /// step says it failed).</summary>
    internal async Task<bool> SetSteppedForFirstOfficerAsync(string key, double value, SimConnectManager sim)
    {
        if (A350SteppedSelector.ForRow(key) is not { } knob || !_rows.TryGetValue(key, out var row) || row.Control == null)
            return false;
        _sim = sim;
        int target = (int)Math.Round(value);
        if (SteppedRefusal(row, knob, target, sim, row.Name) is { } refusal)
        {
            Log.Warn("A350", $"{key}: {refusal}");
            return false;
        }
        if (!CanLand(sim))
            return false;
        return await RunSteppedAsync(row, knob, target, sim, null, speak: false);
    }

    /// <summary>Steps the knob to <paramref name="target"/>: its state read fresh, one string of steps for the one knob, the state read
    /// again on its next update and stepped again while it is off the target, in all at most <see cref="A350SteppedSelector.MaxSteps"/>
    /// events. True when the state shows the target. A newer run of the row takes over silently.</summary>
    private async Task<bool> RunSteppedAsync(A350PlacedRow row, A350SteppedKnob knob, int target, SimConnectManager sim,
        ScreenReaderAnnouncer? announcer, bool speak)
    {
        int run = ++_nextRunId;
        _latestRunByRow[row.Key] = run;
        bool Superseded() => _disposed || _latestRunByRow.GetValueOrDefault(row.Key) != run;
        string name = speak ? SaidName(row.Key, row.Name) : row.Name;   // taken now: the press's origin is gone by the read-back
        _steppedQuietUntil[row.Key] = long.MaxValue;
        _steppedInFlight[row.Key] = target;
        try
        {
            int sent = 0;
            double? state = await ReadFresh(sim, row.Key, ReadoutTimeoutMs);
            while (!Superseded())
            {
                var steps = A350SteppedSelector.Plan(state, target, knob.Positions);
                if (steps == null)
                {
                    // Unread, or none of the knob's positions: nothing is sent on a guess.
                    Log.Warn("A350", $"{row.Key}: state {(state is double s ? A350WritePlan.Format(s) : "unread")} after {sent} steps; nothing more sent");
                    if (speak) announcer?.Announce(sent == 0 ? A350WritePlan.UnknownPositionRefusal : $"{name} not confirmed");
                    return false;
                }
                if (steps.Count == 0)
                    return true;
                if (sent >= A350SteppedSelector.MaxSteps)
                    break;
                var batch = steps.Take(A350SteppedSelector.MaxSteps - sent).ToList();
                Send(sim, A350SteppedSelector.Rpn(row.Control!, batch));
                sent += batch.Count;
                state = await ReadFresh(sim, row.Key, ReadoutTimeoutMs);   // on a later update, never in the string
            }
            if (Superseded())
                return false;
            // The steps are spent short of the pick: the knob's travel was held or the aircraft did not follow.
            ReRead(row.Key, sim);
            if (speak && announcer != null && state is double stopped)
                announcer.Announce($"{name} {A350SteppedSelector.Reached((int)Math.Round(stopped), knob.Names)}");
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"A step run of {row.Key} failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (_latestRunByRow.GetValueOrDefault(row.Key) == run)
            {
                _steppedInFlight.Remove(row.Key);
                _steppedQuietUntil[row.Key] = Clock() + SteppedEchoMs;
            }
        }
    }
}
