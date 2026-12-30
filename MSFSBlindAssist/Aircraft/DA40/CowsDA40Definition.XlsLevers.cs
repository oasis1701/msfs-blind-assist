using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The XLS's mixture and propeller levers, spoken where they come to rest (DA40X-13), whoever moved
/// them: the simulator's keys, hardware, the aircraft's own scripts. Pulled to cut-off with the keys,
/// the mixture used to say nothing, and all the pilot heard was "Engine: Stopped".
///
/// ⚠️ THE THROTTLE STAYS SILENT, as the NG's power lever does (DA40-9). It is worked all the way down an
/// approach, the engine note answers it, and E reads it; the airliners that speak a thrust lever speak
/// its detents, which are states, and this throttle has none.
///
/// Never a second voice (CORE-7). What MSFSBA sets is taken as heard when it is written
/// (<see cref="NoteLeverSetByUs"/>, from the panel's own write, so the First Officer's steps are covered
/// too), and while Set Best Mixture, Cycle Propeller or the narrated auto-start works a lever, that
/// speaks for it (<see cref="LeverSpokenElsewhere"/>).
/// </summary>
public partial class CowsDA40Definition
{
    private const string PropLeverKey = "DA40_XLS_PROP_SET";
    private const string MixtureLeverKey = "DA40_XLS_MIXTURE_SET";

    /// <summary>
    /// How long after the auto-start ends its last lever movement is still its own: the levers and the
    /// script's flag ride the 1 Hz batch, so over one period.
    /// </summary>
    private const int AutoStartLeverQuietMs = 2500;

    private readonly Dictionary<string, DA40LeverSettle> _levers = new(StringComparer.Ordinal)
    {
        [PropLeverKey] = new(PropellerWords),
        [MixtureLeverKey] = new(MixtureWords)
    };

    private System.Windows.Forms.Timer? _leverTimer;
    private ScreenReaderAnnouncer? _leverAnnouncer;
    private DateTime _leverQuietUntil = DateTime.MinValue;

    /// <summary>A lever in whole percent, 0 to 100.</summary>
    private static int LeverPercent(double percent)
        => (int)Math.Round(Math.Clamp(percent, 0, 100), MidpointRounding.AwayFromZero);

    internal static string PropellerWords(double percent) => $"Propeller {LeverPercent(percent)} percent";

    internal static string MixtureWords(double percent) => LeverPercent(percent) switch
    {
        0 => "Mixture idle cut-off",
        100 => "Mixture full rich",
        int p => $"Mixture {p} percent"
    };

    /// <summary>A lever's position as the readouts say it after its name: "21 percent".</summary>
    internal static string LeverPositionText(double percent) => $"{LeverPercent(percent)} percent";

    /// <summary>
    /// Whether something else is speaking for this lever now: Set Best Mixture says where it stopped,
    /// Cycle Propeller what the cycle did, the auto-start each of its steps.
    /// </summary>
    private bool LeverSpokenElsewhere(string varKey, DateTime now)
        => _autoActive || now < _leverQuietUntil
           || (varKey == MixtureLeverKey ? _bestMixture != null : _propCycleTimer != null);

    /// <summary>The auto-start ended: its last lever movement may still be on its way.</summary>
    private void NoteAutoStartEnded(DateTime now) => _leverQuietUntil = now.AddMilliseconds(AutoStartLeverQuietMs);

    /// <summary>MSFSBA set a lever and whatever set it says so.</summary>
    internal void NoteLeverSetByUs(string varKey, double percent, DateTime now) => _levers[varKey].Said(percent, now);

    /// <summary>A lever was delivered. After a load it is recorded, never spoken (DA40-14).</summary>
    internal void NoteLeverValue(string varKey, double value, DateTime now)
    {
        if (!_levers.TryGetValue(varKey, out var lever)) return;
        if (_loadSettle.Settling || LeverSpokenElsewhere(varKey, now)) lever.Adopt(value);
        else lever.Observe(value, now);
    }

    /// <summary>The levers that have come to rest, as one line; empty when there is nothing to say.</summary>
    internal string DueLeverCalls(DateTime now, Func<string, bool> muted)
    {
        var said = new List<string>();
        foreach (var (key, lever) in _levers)
        {
            if (LeverSpokenElsewhere(key, now)) lever.AdoptPending();
            else if (lever.Due(now) is string words && !muted(key)) said.Add(words);
        }
        return string.Join(". ", said);
    }

    private void NoteLever(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        if (!_levers.ContainsKey(varKey)) return;
        _leverAnnouncer = announcer;
        NoteLeverValue(varKey, value, DateTime.UtcNow);
        if (!_levers[varKey].HasPending) return;
        if (_leverTimer == null)
        {
            _leverTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _leverTimer.Tick += (_, _) => UnderLoadSettle(_leverAnnouncer, FlushLevers);
        }
        _leverTimer.Start();
    }

    private void FlushLevers()
    {
        // The Ctrl+M mute is checked here: this speaks from a timer, outside the monitor gate.
        string said = DueLeverCalls(DateTime.UtcNow, Muted);
        if (!_levers.Values.Any(l => l.HasPending)) _leverTimer?.Stop();
        // Queued, as the trim call-out is: a lever at cut-off must not cut off "Engine: Stopped".
        if (said.Length > 0) _leverAnnouncer?.Announce(said);
    }

    /// <summary>Stops the timer and forgets the levers. Called when the aircraft is switched away.</summary>
    private void StopLeverAnnounce()
    {
        _leverTimer?.Stop();
        _leverTimer?.Dispose();
        _leverTimer = null;
        _leverAnnouncer = null;
        _leverQuietUntil = DateTime.MinValue;
        foreach (var lever in _levers.Values) lever.Reset();
    }
}
