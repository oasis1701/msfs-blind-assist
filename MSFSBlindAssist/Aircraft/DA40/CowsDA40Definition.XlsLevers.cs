using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The XLS's mixture and propeller levers, spoken where they come to rest (DA40X-13), whoever moved
/// them: the simulator's keys, hardware, the aircraft's own scripts. Pulled to cut-off with the keys,
/// the mixture used to say nothing, and all the pilot heard was "Engine: Stopped".
///
/// ⚠️ EVERYTHING HERE IS FAST-SAMPLED (<see cref="FastLever"/>), the two levers and what decides whether
/// they may speak: on the 1 Hz batch a tap was answered one to two seconds late. A signal left on the
/// batch arrives up to a second after a lever it explains, and the lever has spoken by then.
///
/// ⚠️ THE THROTTLE'S POSITION STAYS SILENT, as the NG's power lever's does (DA40-9): what the pilot sets
/// with either is the power, and the power call-out speaks that (DA40-25). E reads the position; the
/// airliners that speak a thrust lever speak its detents, which are states, and this throttle has none.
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

    /// <summary>The aircraft's own flag: its Set Best Mixture is walking the lever, whoever started it.</summary>
    private const string MixtureWalkKey = "DA40_XLS_MIXTURE_WALK";

    /// <summary>
    /// The auto-start's running flag again, for the levers alone. ⚠️ A key of its own beside the batched
    /// DA40_XLS_AUTO_ACTIVE (VAR-7: this one is not in the batch): the narration needs that one, in
    /// step with the script's counter, which is residue from the last run until the batch brings both.
    /// </summary>
    private const string AutoStartLeversKey = "DA40_XLS_AUTO_LEVERS";

    /// <summary>
    /// How long after the auto-start ends a lever movement is still its own. Its flag and the levers are
    /// both read per frame but separately, so this only covers one arriving a few frames behind.
    /// </summary>
    private const int AutoStartLeverQuietMs = 500;

    private readonly Dictionary<string, DA40LeverSettle> _levers = new(StringComparer.Ordinal)
    {
        [PropLeverKey] = new(PropellerWords),
        [MixtureLeverKey] = new(MixtureWords)
    };

    private System.Windows.Forms.Timer? _leverTimer;
    private ScreenReaderAnnouncer? _leverAnnouncer;
    private DateTime _leverQuietUntil = DateTime.MinValue;
    private bool _autoStartMovesLevers;

    /// <summary>
    /// Read on its own SIM_FRAME subscription, as both altimeters are. It is seeded at connect (SIM-19), so
    /// a lever that never moves is still in the cache for E, P and the First Officer.
    /// </summary>
    private static SimVarDefinition FastLever(SimVarDefinition def)
    {
        def.ExcludeFromBatch = true;
        def.HighFrequency = true;
        return def;
    }

    /// <summary>The two silent flags that decide whether a lever may speak.</summary>
    private static void AddLeverFlags(Dictionary<string, SimVarDefinition> v)
    {
        v[MixtureWalkKey] = FastLever(Capture("MIXTURE_SET_BEST", "Mixture Walk"));
        v[AutoStartLeversKey] = FastLever(Capture("INPUT_START", "Auto-start Levers"));
    }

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
        => _autoStartMovesLevers || now < _leverQuietUntil
           || (varKey == MixtureLeverKey ? _bestMixture != null : _propCycleTimer != null);

    /// <summary>MSFSBA set a lever and whatever set it says so.</summary>
    internal void NoteLeverSetByUs(string varKey, double percent, DateTime now) => _levers[varKey].Said(percent, now);

    /// <summary>A lever, or one of its two flags, was delivered. After a load a lever is recorded, never spoken (DA40-14).</summary>
    internal void NoteLeverValue(string varKey, double value, DateTime now)
    {
        if (varKey == MixtureWalkKey) { _levers[MixtureLeverKey].Walking = value > 0.5; return; }
        if (varKey == AutoStartLeversKey)
        {
            // Any positive reading is running, -1 the shutdown script (DA40_XLS_AUTO_ACTIVE).
            bool running = value > 0.001;
            if (_autoStartMovesLevers && !running) _leverQuietUntil = now.AddMilliseconds(AutoStartLeverQuietMs);
            _autoStartMovesLevers = running;
            return;
        }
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
        NoteLeverValue(varKey, value, DateTime.UtcNow);
        if (!_levers.TryGetValue(varKey, out var lever) || !lever.HasPending) return;
        _leverAnnouncer = announcer;
        if (_leverTimer == null)
        {
            // Polled, not restarted, because the two levers settle apart; short, because what it adds
            // is heard as delay. It runs only while a call waits.
            _leverTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _leverTimer.Tick += (_, _) => UnderLoadSettle(_leverAnnouncer, FlushLevers);
        }
        if (!_leverTimer.Enabled) _leverTimer.Start();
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
        _autoStartMovesLevers = false;
        foreach (var lever in _levers.Values) lever.Reset();
    }
}
